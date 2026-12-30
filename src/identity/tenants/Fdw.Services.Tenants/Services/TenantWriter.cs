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
    private readonly ILogger<TenantWriter> _logger;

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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<Guid>> Create(NewTenant tenant, CancellationToken cancellationToken = default)
    {
        var implementation = Requested(tenant);
        if (!implementation.HasSucceeded(out var implementationValue) || implementationValue is not { } requested)
            return implementation.PassUp<Guid>();

        var all = await _tenants.Get(cancellationToken).ConfigureAwait(false);
        if (!all.HasSucceeded(out var allValue) || allValue is not { } existing)
            return all.PassUp<Guid>();
        if (Taken(existing, null, tenant.Name, tenant.Slug) is { } taken)
            return Failure.From(TenantWriterLog<TenantWriter>.NameOrSlugTaken(_logger, taken));

        // The colors a new tenant starts with are the global tenant's (FDW-3925).
        if (existing.FirstOrDefault(other => IsGlobal(other.Implementation)) is not { } palette)
            return Failure.From(TenantWriterLog<TenantWriter>.GlobalTenantNotFound(_logger));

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

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Write(ITenantImplementationConfiguration record, string implementation, string name, CancellationToken cancellationToken)
    {
        var made = await _tenants.Create(record, DomainName, implementation, name, cancellationToken).ConfigureAwait(false);
        if (made.IsSuccess)
            TenantWriterLog<TenantWriter>.TenantMade(_logger, record.Id, record.Slug, implementation);
        return made;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Update(Guid tenantId, TenantChange change, CancellationToken cancellationToken = default)
    {
        if (change.Name is { } name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return Failure.From(TenantWriterLog<TenantWriter>.NameRequired(_logger));

            var all = await _tenants.Get(cancellationToken).ConfigureAwait(false);
            if (!all.HasSucceeded(out var allValue) || allValue is not { } existing)
                return all.PassUp();
            if (Taken(existing, tenantId, name) is { } taken)
                return Failure.From(TenantWriterLog<TenantWriter>.NameOrSlugTaken(_logger, taken));
        }

        // A part the change leaves out keeps what the store holds, because the change is made on the record reread in the same unit.
        var changed = await _tenants.Change(
            tenantId,
            record =>
            {
                if (change.IsActive == false && IsGlobal(record.Implementation))
                    return Failure.From(TenantWriterLog<TenantWriter>.GlobalTenantProtected(_logger, tenantId));

                if (change.Name is { } renamed) record.Name = renamed;
                if (change.IsActive is { } active) record.IsActive = active;
                if (change.ConnectionName is { } connection) record.ConnectionName = connection;
                return Result.Succeeded();
            },
            cancellationToken).ConfigureAwait(false);
        if (!changed.IsSuccess)
            return changed.PassUp();

        TenantWriterLog<TenantWriter>.TenantChanged(_logger, tenantId);
        return Result.Succeeded();
    }

    /// <inheritdoc/>
    /// <remarks>Its organizations go first, because each belongs to it.</remarks>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Delete(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var current = await Existing(tenantId, cancellationToken).ConfigureAwait(false);
        if (!current.HasSucceeded(out var currentValue) || currentValue is not { } tenant)
            return current.PassUp();
        if (IsPermanent(tenant.Implementation))
            return Failure.From(TenantWriterLog<TenantWriter>.PermanentTenantProtected(_logger, tenantId, tenant.Implementation));

        var organizations = await _organizations.DeleteAll(tenantId, cancellationToken).ConfigureAwait(false);
        if (!organizations.IsSuccess)
            return organizations;

        return await DeleteTenant(tenantId, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> SetDeleted(Guid tenantId, bool isDeleted, CancellationToken cancellationToken = default)
        => isDeleted ? MarkDeleted(tenantId, cancellationToken) : Restore(tenantId, cancellationToken);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> MarkDeleted(Guid tenantId, CancellationToken cancellationToken)
    {
        var current = await _tenants.Get(tenantId, cancellationToken).ConfigureAwait(false);
        if (!current.HasSucceeded(out var currentValue))
            return current.PassUp();
        if (currentValue is not { } tenant)
        {
            // A tenant already deleted is what the caller asked for, so nothing is written.
            return (await Deleted(tenantId, cancellationToken).ConfigureAwait(false)).WithoutValue();
        }

        if (IsPermanent(tenant.Implementation))
            return Failure.From(TenantWriterLog<TenantWriter>.PermanentTenantProtected(_logger, tenantId, tenant.Implementation));

        return tenant.IsActive
            ? Failure.From(TenantWriterLog<TenantWriter>.TenantStillActive(_logger, tenantId))
            : await DeleteTenant(tenantId, cancellationToken).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Restore(Guid tenantId, CancellationToken cancellationToken)
    {
        var all = await _tenants.Get(cancellationToken).ConfigureAwait(false);
        if (!all.HasSucceeded(out var allValue) || allValue is not { } existing)
            return all.PassUp();

        // A tenant that is not deleted is what the caller asked for, so nothing is written.
        if (existing.Any(tenant => tenant.Id == tenantId))
            return Result.Succeeded();

        var deleted = await Deleted(tenantId, cancellationToken).ConfigureAwait(false);
        if (!deleted.HasSucceeded(out var deletedValue) || deletedValue is not { } gone)
            return deleted.PassUp();

        // A deleted tenant's name and slug are free, so another tenant may have taken either since.
        if (Taken(existing, tenantId, gone.Name, gone.Slug) is { } taken)
            return Failure.From(TenantWriterLog<TenantWriter>.NameOrSlugTaken(_logger, taken));

        var restored = await _tenants.Restore(tenantId, cancellationToken).ConfigureAwait(false);
        if (!restored.IsSuccess)
            return restored.PassUp();

        TenantWriterLog<TenantWriter>.TenantRestored(_logger, tenantId);
        return Result.Succeeded();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<ITenantImplementationConfiguration>> Deleted(Guid tenantId, CancellationToken cancellationToken)
    {
        var deleted = await _tenants.GetDeleted(cancellationToken).ConfigureAwait(false);
        if (!deleted.HasSucceeded(out var deletedValue) || deletedValue is not { } gone)
            return deleted.PassUp<ITenantImplementationConfiguration>();

        return gone.FirstOrDefault(tenant => tenant.Id == tenantId) is { } found
            ? Result<ITenantImplementationConfiguration>.Succeeded(found)
            : Failure.From(TenantLookupLog<TenantWriter>.TenantNotFound(_logger, tenantId));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> DeleteTenant(Guid tenantId, CancellationToken cancellationToken)
    {
        var deleted = await _tenants.Delete(tenantId, cancellationToken).ConfigureAwait(false);
        if (!deleted.IsSuccess)
            return deleted;

        TenantWriterLog<TenantWriter>.TenantDeleted(_logger, tenantId);
        return Result.Succeeded();
    }

    // What the new tenant is to be, refused before anything is read when the request leaves something out or asks for a second global tenant.
    [ReturnsResultCodes(41002)]
    [ReturnsResultCodeRange(20001, 20003)]
    private Result<ITenantType> Requested(NewTenant tenant)
    {
        if (string.IsNullOrWhiteSpace(tenant.Name))
            return Failure.From(TenantWriterLog<TenantWriter>.NameRequired(_logger));
        if (string.IsNullOrWhiteSpace(tenant.Slug))
            return Failure.From(TenantWriterLog<TenantWriter>.SlugRequired(_logger));

        var found = TenantTypes.ByName(tenant.Implementation);
        if (ReferenceEquals(found, TenantTypes.NotFound))
            return Failure.From(TenantWriterLog<TenantWriter>.ImplementationNotFound(_logger, tenant.Implementation));

        return found.IsGlobal
            ? Failure.From(TenantWriterLog<TenantWriter>.GlobalTenantExists(_logger, tenant.Slug))
            : Result<ITenantType>.Succeeded(found);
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

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<ITenantImplementationConfiguration>> Existing(Guid tenantId, CancellationToken cancellationToken)
    {
        var found = await _tenants.Get(tenantId, cancellationToken).ConfigureAwait(false);
        return !found.HasSucceeded(out var foundValue) || foundValue is not null
            ? found
            : Failure.From(TenantLookupLog<TenantWriter>.TenantNotFound(_logger, tenantId));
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
