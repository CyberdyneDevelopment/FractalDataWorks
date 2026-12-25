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
using Fdw.Services.Organizations.Configuration;
using Fdw.Services.Organizations.Logging;
using Fdw.Services.Tenants;
using Fdw.Services.Tenants.Logging;

namespace Fdw.Services.Organizations;

/// <summary>Makes, changes and deletes organizations through the organization domain's provider, so each write is a version (FDW-9990).</summary>
public sealed class OrganizationWriter : IOrganizationWriter
{
    /// <summary>The domain an organization's row states.</summary>
    public const string DomainName = "Organization";

    // A read of every organization of a tenant: the count is the store's, and the page has to state one.
    private const int EveryRow = int.MaxValue - 1;

    private readonly IOrganizationConfigurationProvider _organizations;
    private readonly IDomainRecordProvider<OrganizationDomainConfiguration> _records;
    private readonly ITenantConfigurationProvider _tenants;
    private readonly IEnumerable<ICreatedWith<NewOrganization>> _createdWith;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="OrganizationWriter"/> class.</summary>
    /// <param name="organizations">Reads and writes the configured organizations.</param>
    /// <param name="records">Reads the organizations a tenant has, as records.</param>
    /// <param name="tenants">Answers whether a new organization's tenant exists.</param>
    /// <param name="createdWith">What the host's packages make with an organization, when a request asks for it.</param>
    /// <param name="logger">Logger for this writer.</param>
    public OrganizationWriter(
        IOrganizationConfigurationProvider organizations, IDomainRecordProvider<OrganizationDomainConfiguration> records, ITenantConfigurationProvider tenants,
        IEnumerable<ICreatedWith<NewOrganization>> createdWith, ILogger<OrganizationWriter>? logger = null)
    {
        _organizations = organizations;
        _records = records;
        _tenants = tenants;
        _createdWith = createdWith;
        _logger = logger ?? NullLogger<OrganizationWriter>.Instance;
    }

    /// <inheritdoc/>
    public Task<IGenericResult> CheckParts(NewOrganization organization, CancellationToken cancellationToken = default)
        => CreationRun.Check(organization, Called(organization), _createdWith, _logger, cancellationToken);

    /// <inheritdoc/>
    public async Task<IGenericResult<Guid>> Create(NewOrganization organization, CancellationToken cancellationToken = default)
    {
        var allowed = await MayBeMade(organization, cancellationToken).ConfigureAwait(false);
        if (allowed.IsFailure)
            return allowed.ToNewResult<Guid>();

        // Both ids are settled before the first write: the row names its default workspace, which is made after it. A request that states none has it minted here.
        var organizationId = organization.Id is { } stated ? stated : Guid.CreateVersion7();
        var workspaceId = organization.DefaultWorkspaceId is { } statedWorkspace ? statedWorkspace : Guid.CreateVersion7();
        var request = organization with { Id = organizationId, DefaultWorkspaceId = workspaceId };

        return await CreationRun.Run(
            request, organizationId, Called(request), _createdWith,
            token => Write(request, organizationId, token),
            token => RemoveRow(organizationId, token),
            _logger, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<IGenericResult> Remove(NewOrganization organization, CancellationToken cancellationToken = default)
        => organization.Id is { } organizationId
            ? await CreationRun.Remove(organization, organizationId, Called(organization), _createdWith, token => RemoveRow(organizationId, token), _logger).ConfigureAwait(false)
            : GenericResult.Success();

    private static string Called(NewOrganization organization) => string.Concat("organization '", organization.Slug, "'");

    private async Task<IGenericResult> Write(NewOrganization organization, Guid organizationId, CancellationToken cancellationToken)
    {
        var type = OrganizationTypes.ByName(organization.Type);
        var record = type.NewRecord();
        record.Id = organizationId;
        record.TenantId = organization.TenantId;
        record.Slug = organization.Slug;
        record.IsDefault = organization.IsDefault;
        record.IsAdminOrg = false;
        record.IsActive = true;
        record.DefaultWorkspaceId = organization.DefaultWorkspaceId;
        var made = await _organizations.Create(record, DomainName, type.Name, organization.Name, cancellationToken).ConfigureAwait(false);
        if (made.IsSuccess)
            OrganizationWriterLog.OrganizationMade(_logger, organizationId, organization.Slug, organization.TenantId);
        return made;
    }

    // Removes the row of an organization that was just made, the default one too: the tenant it was made for is not kept. A row that is not there is what is asked for.
    private async Task<IGenericResult> RemoveRow(Guid organizationId, CancellationToken cancellationToken)
    {
        var found = await _organizations.Get(organizationId, cancellationToken).ConfigureAwait(false);
        return found.IsFailure || found.Value is null
            ? found
            : await _organizations.Delete(organizationId, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<IGenericResult> Update(Guid organizationId, OrganizationChange change, CancellationToken cancellationToken = default)
    {
        var current = await Existing(organizationId, cancellationToken).ConfigureAwait(false);
        if (current.IsFailure || current.Value is not { } organization)
            return current;

        if (change.Name is { } name)
        {
            var free = await NameIsFree(organization, name, cancellationToken).ConfigureAwait(false);
            if (free.IsFailure)
                return free;
        }

        // A part the change leaves out keeps what the store holds, because the change is made on the record reread in the same unit.
        var changed = await _organizations.Change(
            organizationId,
            record =>
            {
                if (change.IsActive == false && record.IsDefault)
                    return GenericResult.Failure(OrganizationWriterLog.DefaultOrganizationProtected(_logger, organizationId));

                if (change.Name is { } renamed) record.Name = renamed;
                if (change.IsActive is { } active) record.IsActive = active;
                return GenericResult.Success();
            },
            cancellationToken).ConfigureAwait(false);
        if (changed.IsFailure)
            return changed;

        OrganizationWriterLog.OrganizationChanged(_logger, organizationId);
        return GenericResult.Success();
    }

    /// <inheritdoc/>
    public async Task<IGenericResult> Delete(Guid organizationId, CancellationToken cancellationToken = default)
    {
        var current = await Existing(organizationId, cancellationToken).ConfigureAwait(false);
        if (current.IsFailure || current.Value is not { } organization)
            return current;
        if (organization.IsDefault)
            return GenericResult.Failure(OrganizationWriterLog.DefaultOrganizationProtected(_logger, organizationId));

        var deleted = await _organizations.Delete(organizationId, cancellationToken).ConfigureAwait(false);
        if (deleted.IsFailure)
            return deleted;

        OrganizationWriterLog.OrganizationDeleted(_logger, organizationId);
        return GenericResult.Success();
    }

    /// <inheritdoc/>
    public async Task<IGenericResult> DeleteAll(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var read = await OfTenant(tenantId, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value is not { } organizations)
            return read;

        foreach (var organization in organizations)
        {
            var deleted = await _organizations.Delete(organization.Id, cancellationToken).ConfigureAwait(false);
            if (deleted.IsFailure)
                return deleted;

            OrganizationWriterLog.OrganizationDeleted(_logger, organization.Id);
        }

        return GenericResult.Success();
    }

    // What must be true of a new organization: it has a name, a slug and a type this host has, its tenant exists, no other organization of the tenant answers to either text, and a
    // default organization is made only for a tenant that has none.
    private async Task<IGenericResult> MayBeMade(NewOrganization organization, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(organization.Name))
            return GenericResult.Failure(OrganizationWriterLog.NameRequired(_logger));
        if (string.IsNullOrWhiteSpace(organization.Slug))
            return GenericResult.Failure(OrganizationWriterLog.SlugRequired(_logger));
        if (ReferenceEquals(OrganizationTypes.ByName(organization.Type), OrganizationTypes.NotFound))
            return GenericResult.Failure(OrganizationWriterLog.TypeNotFound(_logger, organization.Type));

        var tenant = await _tenants.Get(organization.TenantId, cancellationToken).ConfigureAwait(false);
        if (tenant.IsFailure)
            return tenant;
        if (tenant.Value is null)
            return GenericResult.Failure(TenantLookupLog.TenantNotFound(_logger, organization.TenantId));

        var read = await OfTenant(organization.TenantId, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value is not { } existing)
            return read;
        if (Taken(existing, null, organization.Name, organization.Slug) is { } taken)
            return GenericResult.Failure(OrganizationWriterLog.NameOrSlugTaken(_logger, taken, organization.TenantId));

        return organization.IsDefault && existing.Any(other => other.IsDefault)
            ? GenericResult.Failure(OrganizationWriterLog.DefaultOrganizationExists(_logger, organization.TenantId, organization.Slug))
            : GenericResult.Success();
    }

    private async Task<IGenericResult> NameIsFree(IOrganizationImplementationConfiguration organization, string name, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(name))
            return GenericResult.Failure(OrganizationWriterLog.NameRequired(_logger));

        var read = await OfTenant(organization.TenantId, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value is not { } existing)
            return read;

        return Taken(existing, organization.Id, name) is { } taken
            ? GenericResult.Failure(OrganizationWriterLog.NameOrSlugTaken(_logger, taken, organization.TenantId))
            : GenericResult.Success();
    }

    private async Task<IGenericResult<IReadOnlyList<OrganizationDomainConfiguration>>> OfTenant(Guid tenantId, CancellationToken cancellationToken)
    {
        var page = await _records.Get(TenantOrganizations.Query(tenantId, 0, EveryRow), cancellationToken).ConfigureAwait(false);
        if (page.IsFailure || page.Value is not { } read)
            return page.ToNewResult<IReadOnlyList<OrganizationDomainConfiguration>>();

        var organizations = await read.Items.ToListAsync(cancellationToken).ConfigureAwait(false);
        return read.Outcome.IsFailure
            ? read.Outcome.ToNewResult<IReadOnlyList<OrganizationDomainConfiguration>>()
            : GenericResult<IReadOnlyList<OrganizationDomainConfiguration>>.Success(organizations);
    }

    // The first text another organization of the tenant already has as its name or its slug, whatever its case. One search finds an organization by either, so a
    // text two of them answer to would find neither.
    private static string? Taken(IReadOnlyList<OrganizationDomainConfiguration> existing, Guid? except, params ReadOnlySpan<string> texts)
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

    private async Task<IGenericResult<IOrganizationImplementationConfiguration>> Existing(Guid organizationId, CancellationToken cancellationToken)
    {
        var found = await _organizations.Get(organizationId, cancellationToken).ConfigureAwait(false);
        return found.IsFailure || found.Value is not null
            ? found
            : GenericResult<IOrganizationImplementationConfiguration>.Failure(OrganizationLookupLog.OrganizationNotFound(_logger, organizationId));
    }
}
