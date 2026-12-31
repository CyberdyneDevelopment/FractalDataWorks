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
    private readonly ILogger<OrganizationWriter> _logger;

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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> CheckParts(NewOrganization organization, CancellationToken cancellationToken = default)
        => CreationRun.Check(organization, Called(organization), _createdWith, _logger, cancellationToken);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<Guid>> Create(NewOrganization organization, CancellationToken cancellationToken = default)
    {
        var allowed = await MayBeMade(organization, cancellationToken).ConfigureAwait(false);
        if (!allowed.IsSuccess)
            return allowed.PassUp<Guid>();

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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Remove(NewOrganization organization, CancellationToken cancellationToken = default)
        => organization.Id is { } organizationId
            ? await CreationRun.Remove(organization, organizationId, Called(organization), _createdWith, token => RemoveRow(organizationId, token), _logger).WaitAsync(cancellationToken).ConfigureAwait(false)
            : Result.Succeeded();

    private static string Called(NewOrganization organization) => string.Concat("organization '", organization.Slug, "'");

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> Write(NewOrganization organization, Guid organizationId, CancellationToken cancellationToken)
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
            OrganizationWriterLog<OrganizationWriter>.OrganizationMade(_logger, organizationId, organization.Slug, organization.TenantId);
        return made;
    }

    // Removes the row of an organization that was just made, the default one too: the tenant it was made for is not kept. A row that is not there is what is asked for.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> RemoveRow(Guid organizationId, CancellationToken cancellationToken)
    {
        var found = await _organizations.Get(organizationId, cancellationToken).ConfigureAwait(false);
        if (found.IsNone) return Result.Succeeded();

        return found.IsSuccess
            ? await _organizations.Delete(organizationId, cancellationToken).ConfigureAwait(false)
            : found.PassUp();
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Update(Guid organizationId, OrganizationChange change, CancellationToken cancellationToken = default)
    {
        var current = await Existing(organizationId, cancellationToken).ConfigureAwait(false);
        if (!current.HasSucceeded(out var currentValue) || currentValue is not { } organization)
            return current.PassUp();

        if (change.Name is { } name)
        {
            var free = await NameIsFree(organization, name, cancellationToken).ConfigureAwait(false);
            if (!free.IsSuccess)
                return free;
        }

        // A part the change leaves out keeps what the store holds, because the change is made on the record reread in the same unit.
        var changed = await _organizations.Change(
            organizationId,
            record =>
            {
                if (change.IsActive == false && record.IsDefault)
                    return Failure.From(OrganizationWriterLog<OrganizationWriter>.DefaultOrganizationProtected(_logger, organizationId));

                if (change.Name is { } renamed) record.Name = renamed;
                if (change.IsActive is { } active) record.IsActive = active;
                return Result.Succeeded();
            },
            cancellationToken).ConfigureAwait(false);
        if (!changed.IsSuccess)
            return changed.PassUp();

        OrganizationWriterLog<OrganizationWriter>.OrganizationChanged(_logger, organizationId);
        return Result.Succeeded();
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Delete(Guid organizationId, CancellationToken cancellationToken = default)
    {
        var current = await Existing(organizationId, cancellationToken).ConfigureAwait(false);
        if (!current.HasSucceeded(out var currentValue) || currentValue is not { } organization)
            return current.PassUp();
        if (organization.IsDefault)
            return Failure.From(OrganizationWriterLog<OrganizationWriter>.DefaultOrganizationProtected(_logger, organizationId));

        var deleted = await _organizations.Delete(organizationId, cancellationToken).ConfigureAwait(false);
        if (!deleted.IsSuccess)
            return deleted;

        OrganizationWriterLog<OrganizationWriter>.OrganizationDeleted(_logger, organizationId);
        return Result.Succeeded();
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> DeleteAll(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var read = await OfTenant(tenantId, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } organizations)
            return read.PassUp();

        foreach (var organization in organizations)
        {
            var deleted = await _organizations.Delete(organization.Id, cancellationToken).ConfigureAwait(false);
            if (!deleted.IsSuccess)
                return deleted;

            OrganizationWriterLog<OrganizationWriter>.OrganizationDeleted(_logger, organization.Id);
        }

        return Result.Succeeded();
    }

    // What must be true of a new organization: it has a name, a slug and a type this host has, its tenant exists, no other organization of the tenant answers to either text, and a
    // default organization is made only for a tenant that has none.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> MayBeMade(NewOrganization organization, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(organization.Name))
            return Failure.From(OrganizationWriterLog<OrganizationWriter>.NameRequired(_logger));
        if (string.IsNullOrWhiteSpace(organization.Slug))
            return Failure.From(OrganizationWriterLog<OrganizationWriter>.SlugRequired(_logger));
        if (ReferenceEquals(OrganizationTypes.ByName(organization.Type), OrganizationTypes.NotFound))
            return Failure.From(OrganizationWriterLog<OrganizationWriter>.TypeNotFound(_logger, organization.Type));

        var tenant = await _tenants.Get(organization.TenantId, cancellationToken).ConfigureAwait(false);
        if (!tenant.HasSucceeded(out var tenantValue))
            return tenant.PassUp();
        if (tenantValue is null)
            return Failure.From(TenantLookupLog<OrganizationWriter>.TenantNotFound(_logger, organization.TenantId));

        var read = await OfTenant(organization.TenantId, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } existing)
            return read.PassUp();
        if (Taken(existing, null, organization.Name, organization.Slug) is { } taken)
            return Failure.From(OrganizationWriterLog<OrganizationWriter>.NameOrSlugTaken(_logger, taken, organization.TenantId));

        return organization.IsDefault && existing.Any(other => other.IsDefault)
            ? Failure.From(OrganizationWriterLog<OrganizationWriter>.DefaultOrganizationExists(_logger, organization.TenantId, organization.Slug))
            : Result.Succeeded();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> NameIsFree(IOrganizationImplementationConfiguration organization, string name, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(name))
            return Failure.From(OrganizationWriterLog<OrganizationWriter>.NameRequired(_logger));

        var read = await OfTenant(organization.TenantId, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } existing)
            return read.PassUp();

        return Taken(existing, organization.Id, name) is { } taken
            ? Failure.From(OrganizationWriterLog<OrganizationWriter>.NameOrSlugTaken(_logger, taken, organization.TenantId))
            : Result.Succeeded();
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<OrganizationDomainConfiguration>>> OfTenant(Guid tenantId, CancellationToken cancellationToken)
    {
        var page = await _records.Get(TenantOrganizations.Query(tenantId, 0, EveryRow), cancellationToken).ConfigureAwait(false);
        if (!page.HasSucceeded(out var pageValue) || pageValue is not { } read)
            return page.PassUp<IReadOnlyList<OrganizationDomainConfiguration>>();

        var organizations = await read.Items.ToListAsync(cancellationToken).ConfigureAwait(false);
        return !read.Outcome.IsSuccess
            ? read.Outcome.PassUp<IReadOnlyList<OrganizationDomainConfiguration>>()
            : Result<IReadOnlyList<OrganizationDomainConfiguration>>.Succeeded(organizations);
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

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IOrganizationImplementationConfiguration>> Existing(Guid organizationId, CancellationToken cancellationToken)
    {
        var found = await _organizations.Get(organizationId, cancellationToken).ConfigureAwait(false);
        return !found.HasSucceeded(out var foundValue) || foundValue is not null
            ? found
            : Failure.From(OrganizationLookupLog<OrganizationWriter>.OrganizationNotFound(_logger, organizationId));
    }
}
