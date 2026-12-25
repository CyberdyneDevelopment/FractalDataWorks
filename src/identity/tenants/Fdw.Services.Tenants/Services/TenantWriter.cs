using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions.Creation;
using Fdw.Services.Creation;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Tenants.Configuration;
using Fdw.Services.Tenants.Logging;

namespace Fdw.Services.Tenants;

/// <summary>Makes, changes, deletes and restores tenants through the tenant domain's provider, so each write is a version (FDW-9987).</summary>
public sealed class TenantWriter : ITenantWriter
{
    /// <summary>The domain a tenant's row states.</summary>
    public const string DomainName = "Tenant";

    private readonly ITenantConfigurationProvider _tenants;
    private readonly IOrganizationWriter _organizations;
    private readonly IEnumerable<ICreatedWith<NewTenant>> _createdWith;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="TenantWriter"/> class.</summary>
    /// <param name="tenants">Reads and writes the configured tenants.</param>
    /// <param name="organizations">Deletes the organizations of a tenant that is removed.</param>
    /// <param name="createdWith">What the host's packages make with a tenant, when a request asks for it.</param>
    /// <param name="logger">Logger for this writer.</param>
    public TenantWriter(
        ITenantConfigurationProvider tenants, IOrganizationWriter organizations, IEnumerable<ICreatedWith<NewTenant>> createdWith, ILogger<TenantWriter>? logger = null)
    {
        _tenants = tenants;
        _organizations = organizations;
        _createdWith = createdWith;
        _logger = logger ?? NullLogger<TenantWriter>.Instance;
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<Guid>> Create(NewTenant tenant, CancellationToken cancellationToken = default)
    {
        var implementation = Requested(tenant);
        if (implementation.IsFailure || implementation.Value is not { } requested)
            return implementation.ToNewResult<Guid>();

        var all = await _tenants.Get(cancellationToken).ConfigureAwait(false);
        if (all.IsFailure || all.Value is not { } existing)
            return all.ToNewResult<Guid>();
        if (Taken(existing, null, tenant.Name, tenant.Slug) is { } taken)
            return GenericResult<Guid>.Failure(TenantWriterLog.NameOrSlugTaken(_logger, taken));

        // The colors a new tenant starts with are the global tenant's (FDW-3925).
        if (existing.FirstOrDefault(other => IsGlobal(other.Implementation)) is not { } palette)
            return GenericResult<Guid>.Failure(TenantWriterLog.GlobalTenantNotFound(_logger));

        var record = requested.NewRecord();
        record.Id = Guid.CreateVersion7();
        record.Slug = tenant.Slug;
        record.IsActive = true;
        record.OrgPrefix = tenant.OrgPrefix;
        record.ConnectionName = tenant.ConnectionName;
        TakePalette(record, palette);

        // The ids are stated before the first write, so what is made with the tenant can name it, and can be removed by them.
        var request = tenant with
        {
            Organization = new NewOrganization(record.Id, tenant.Name, tenant.OrganizationSlug, tenant.DefaultWorkspace, IsDefault: true)
            {
                Id = Guid.CreateVersion7(),
                DefaultWorkspaceId = Guid.CreateVersion7(),
            },
        };
        return await CreationRun.Run(
            request, record.Id, string.Concat("tenant '", tenant.Slug, "'"), _createdWith,
            token => Write(record, requested.Name, tenant.Name, token),
            token => DeleteTenant(record.Id, token),
            _logger, cancellationToken).ConfigureAwait(false);
    }

    private async Task<IGenericResult> Write(ITenantImplementationConfiguration record, string implementation, string name, CancellationToken cancellationToken)
    {
        var made = await _tenants.Create(record, DomainName, implementation, name, cancellationToken).ConfigureAwait(false);
        if (made.IsSuccess)
            TenantWriterLog.TenantMade(_logger, record.Id, record.Slug, implementation);
        return made;
    }

    /// <inheritdoc/>
    public async Task<IGenericResult> Update(Guid tenantId, TenantChange change, CancellationToken cancellationToken = default)
    {
        if (change.Name is { } name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return GenericResult.Failure(TenantWriterLog.NameRequired(_logger));

            var all = await _tenants.Get(cancellationToken).ConfigureAwait(false);
            if (all.IsFailure || all.Value is not { } existing)
                return all;
            if (Taken(existing, tenantId, name) is { } taken)
                return GenericResult.Failure(TenantWriterLog.NameOrSlugTaken(_logger, taken));
        }

        // A part the change leaves out keeps what the store holds, because the change is made on the record reread in the same unit.
        var changed = await _tenants.Change(
            tenantId,
            record =>
            {
                if (change.IsActive == false && IsGlobal(record.Implementation))
                    return GenericResult.Failure(TenantWriterLog.GlobalTenantProtected(_logger, tenantId));

                if (change.Name is { } renamed) record.Name = renamed;
                if (change.IsActive is { } active) record.IsActive = active;
                if (change.ConnectionName is { } connection) record.ConnectionName = connection;
                return GenericResult.Success();
            },
            cancellationToken).ConfigureAwait(false);
        if (changed.IsFailure)
            return changed;

        TenantWriterLog.TenantChanged(_logger, tenantId);
        return GenericResult.Success();
    }

    /// <inheritdoc/>
    /// <remarks>Its organizations go first, because each belongs to it.</remarks>
    public async Task<IGenericResult> Delete(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var current = await Existing(tenantId, cancellationToken).ConfigureAwait(false);
        if (current.IsFailure || current.Value is not { } tenant)
            return current;
        if (IsPermanent(tenant.Implementation))
            return GenericResult.Failure(TenantWriterLog.PermanentTenantProtected(_logger, tenantId, tenant.Implementation));

        var organizations = await _organizations.DeleteAll(tenantId, cancellationToken).ConfigureAwait(false);
        if (organizations.IsFailure)
            return organizations;

        return await DeleteTenant(tenantId, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public Task<IGenericResult> SetDeleted(Guid tenantId, bool isDeleted, CancellationToken cancellationToken = default)
        => isDeleted ? MarkDeleted(tenantId, cancellationToken) : Restore(tenantId, cancellationToken);

    private async Task<IGenericResult> MarkDeleted(Guid tenantId, CancellationToken cancellationToken)
    {
        var current = await _tenants.Get(tenantId, cancellationToken).ConfigureAwait(false);
        if (current.IsFailure)
            return current;
        if (current.Value is not { } tenant)
        {
            // A tenant already deleted is what the caller asked for, so nothing is written.
            var deleted = await Deleted(tenantId, cancellationToken).ConfigureAwait(false);
            return deleted.IsFailure ? deleted : GenericResult.Success();
        }

        if (IsPermanent(tenant.Implementation))
            return GenericResult.Failure(TenantWriterLog.PermanentTenantProtected(_logger, tenantId, tenant.Implementation));

        return tenant.IsActive
            ? GenericResult.Failure(TenantWriterLog.TenantStillActive(_logger, tenantId))
            : await DeleteTenant(tenantId, cancellationToken).ConfigureAwait(false);
    }

    private async Task<IGenericResult> Restore(Guid tenantId, CancellationToken cancellationToken)
    {
        var all = await _tenants.Get(cancellationToken).ConfigureAwait(false);
        if (all.IsFailure || all.Value is not { } existing)
            return all;

        // A tenant that is not deleted is what the caller asked for, so nothing is written.
        if (existing.Any(tenant => tenant.Id == tenantId))
            return GenericResult.Success();

        var deleted = await Deleted(tenantId, cancellationToken).ConfigureAwait(false);
        if (deleted.IsFailure || deleted.Value is not { } gone)
            return deleted;

        // A deleted tenant's name and slug are free, so another tenant may have taken either since.
        if (Taken(existing, tenantId, gone.Name, gone.Slug) is { } taken)
            return GenericResult.Failure(TenantWriterLog.NameOrSlugTaken(_logger, taken));

        var restored = await _tenants.Restore(tenantId, cancellationToken).ConfigureAwait(false);
        if (restored.IsFailure)
            return restored;

        TenantWriterLog.TenantRestored(_logger, tenantId);
        return GenericResult.Success();
    }

    private async Task<IGenericResult<ITenantImplementationConfiguration>> Deleted(Guid tenantId, CancellationToken cancellationToken)
    {
        var deleted = await _tenants.GetDeleted(cancellationToken).ConfigureAwait(false);
        if (deleted.IsFailure || deleted.Value is not { } gone)
            return deleted.ToNewResult<ITenantImplementationConfiguration>();

        return gone.FirstOrDefault(tenant => tenant.Id == tenantId) is { } found
            ? GenericResult<ITenantImplementationConfiguration>.Success(found)
            : GenericResult<ITenantImplementationConfiguration>.Failure(TenantLookupLog.TenantNotFound(_logger, tenantId));
    }

    private async Task<IGenericResult> DeleteTenant(Guid tenantId, CancellationToken cancellationToken)
    {
        var deleted = await _tenants.Delete(tenantId, cancellationToken).ConfigureAwait(false);
        if (deleted.IsFailure)
            return deleted;

        TenantWriterLog.TenantDeleted(_logger, tenantId);
        return GenericResult.Success();
    }

    // What the new tenant is to be, refused before anything is read when the request leaves something out or asks for a second global tenant.
    private IGenericResult<ITenantType> Requested(NewTenant tenant)
    {
        if (string.IsNullOrWhiteSpace(tenant.Name))
            return GenericResult<ITenantType>.Failure(TenantWriterLog.NameRequired(_logger));
        if (string.IsNullOrWhiteSpace(tenant.Slug))
            return GenericResult<ITenantType>.Failure(TenantWriterLog.SlugRequired(_logger));

        var found = TenantTypes.ByName(tenant.Implementation);
        if (ReferenceEquals(found, TenantTypes.NotFound))
            return GenericResult<ITenantType>.Failure(TenantWriterLog.ImplementationNotFound(_logger, tenant.Implementation));

        return found.IsGlobal
            ? GenericResult<ITenantType>.Failure(TenantWriterLog.GlobalTenantExists(_logger, tenant.Slug))
            : GenericResult<ITenantType>.Success(found);
    }

    // The first text another tenant already has as its name or its slug, whatever its case and whatever the store's own rule about case is. One search finds a
    // tenant by either, so a text two tenants answer to would find neither.
    private static string? Taken(IReadOnlyList<ITenantImplementationConfiguration> existing, Guid? except, params ReadOnlySpan<string> texts)
    {
        foreach (var text in texts)
        {
            foreach (var other in existing)
            {
                if (other.Id != except
                    && (string.Equals(other.Name, text, StringComparison.OrdinalIgnoreCase) || string.Equals(other.Slug, text, StringComparison.OrdinalIgnoreCase)))
                    return text;
            }
        }

        return null;
    }

    private async Task<IGenericResult<ITenantImplementationConfiguration>> Existing(Guid tenantId, CancellationToken cancellationToken)
    {
        var found = await _tenants.Get(tenantId, cancellationToken).ConfigureAwait(false);
        return found.IsFailure || found.Value is not null
            ? found
            : GenericResult<ITenantImplementationConfiguration>.Failure(TenantLookupLog.TenantNotFound(_logger, tenantId));
    }

    private static bool IsGlobal(string implementation) => TenantTypes.ByName(implementation).IsGlobal;

    private static bool IsPermanent(string implementation) => TenantTypes.ByName(implementation).IsPermanent;

    private static void TakePalette(ITenantImplementationConfiguration record, ITenantImplementationConfiguration palette)
    {
        record.PrimaryColor = palette.PrimaryColor;
        record.SecondaryColor = palette.SecondaryColor;
        record.AccentColor = palette.AccentColor;
        record.BackgroundColor = palette.BackgroundColor;
        record.SurfaceColor = palette.SurfaceColor;
        record.OverlayColor = palette.OverlayColor;
        record.SuccessColor = palette.SuccessColor;
        record.WarningColor = palette.WarningColor;
        record.ErrorColor = palette.ErrorColor;
        record.InfoColor = palette.InfoColor;
        record.TextMainColor = palette.TextMainColor;
        record.TextMutedColor = palette.TextMutedColor;
        record.DarkModeDefault = palette.DarkModeDefault;
    }
}
