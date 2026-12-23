using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Multitenancy.Configuration;
using Fdw.Services.Multitenancy.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Multitenancy;

/// <summary>Makes, changes and deletes organizations through the organization domain's provider, so each write is a version (FDW-9990).</summary>
public sealed class OrganizationWriter : IOrganizationWriter
{
    /// <summary>The domain an organization's row states, and the one implementation an organization has.</summary>
    public const string DomainName = "Organization";

    // A read of every organization of a tenant: the count is the store's, and the page has to state one.
    private const int EveryRow = int.MaxValue - 1;

    private readonly IOrganizationConfigurationProvider _organizations;
    private readonly IDomainRecordProvider<OrganizationDomainConfiguration> _records;
    private readonly ITenantConfigurationProvider _tenants;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="OrganizationWriter"/> class.</summary>
    /// <param name="organizations">Reads and writes the configured organizations.</param>
    /// <param name="records">Reads the organizations a tenant has, as records.</param>
    /// <param name="tenants">Answers whether a new organization's tenant exists.</param>
    /// <param name="logger">Logger for this writer.</param>
    public OrganizationWriter(
        IOrganizationConfigurationProvider organizations, IDomainRecordProvider<OrganizationDomainConfiguration> records, ITenantConfigurationProvider tenants,
        ILogger<OrganizationWriter>? logger = null)
    {
        _organizations = organizations;
        _records = records;
        _tenants = tenants;
        _logger = logger ?? NullLogger<OrganizationWriter>.Instance;
    }

    /// <inheritdoc/>
    public async Task<IGenericResult<Guid>> Create(NewOrganization organization, CancellationToken cancellationToken = default)
    {
        var allowed = await MayBeMade(organization, cancellationToken).ConfigureAwait(false);
        if (allowed.IsFailure)
            return allowed.ToNewResult<Guid>();

        var record = new OrganizationImplementationConfiguration
        {
            Id = Guid.CreateVersion7(),
            TenantId = organization.TenantId,
            Slug = organization.Slug,
            IsDefault = organization.IsDefault,
            IsAdminOrg = false,
            IsActive = true,
            // As the founding states it (FDW-3668, FDW-4600): nothing is made up here. It is null when the founding makes no workspace.
            DefaultWorkspaceId = organization.DefaultWorkspaceId,
        };
        var made = await _organizations.Create(record, DomainName, DomainName, organization.Name, cancellationToken).ConfigureAwait(false);
        if (made.IsFailure)
            return made.ToNewResult<Guid>();

        OrganizationWriterLog.OrganizationMade(_logger, record.Id, organization.Slug, organization.TenantId);
        return GenericResult<Guid>.Success(record.Id);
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

    // What must be true of a new organization: it has a name and a slug, its tenant exists, no other organization of the tenant answers to either text, and a
    // default organization is made only for a tenant that has none.
    private async Task<IGenericResult> MayBeMade(NewOrganization organization, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(organization.Name))
            return GenericResult.Failure(OrganizationWriterLog.NameRequired(_logger));
        if (string.IsNullOrWhiteSpace(organization.Slug))
            return GenericResult.Failure(OrganizationWriterLog.SlugRequired(_logger));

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
