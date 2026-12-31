using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authorization;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Multitenancy.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Services.Organizations.Logging;
using Fdw.Services.Tenants;
using Fdw.Services.Tenants.Configuration;
using Fdw.Services.Tenants.Logging;

namespace Fdw.Services.Multitenancy;

/// <summary>Answers whether a person may act in a tenant or in one of its organizations, from the configured tenants and the stored memberships (FDW-9988).</summary>
/// <remarks>Every host runs this one implementation. A host with no organization access provider fails the organization question and never answers yes.</remarks>
public sealed class TenantAccess : ITenantAccess
{
    private readonly IOrganizationConfigurationProvider _organizations;
    private readonly IOrgAccessProvider? _organizationAccess;
    private readonly TenantRows _rows;
    private readonly ILogger<TenantAccess> _logger;

    /// <summary>Initializes a new instance of the <see cref="TenantAccess"/> class.</summary>
    /// <param name="tenants">Supplies the configured tenants.</param>
    /// <param name="organizations">Finds the organization a person asks to act in.</param>
    /// <param name="gateways">Supplies the gateway onto the store of the memberships.</param>
    /// <param name="tables">Reads where they are stored, the first time they are asked for.</param>
    /// <param name="logger">Logger for this service.</param>
    /// <param name="organizationAccess">Says what a person holds in an organization; a host without one fails that question and never answers yes.</param>
    public TenantAccess(
        ITenantConfigurationProvider tenants, IOrganizationConfigurationProvider organizations, IConfigurationGatewayProvider gateways, Func<TenantTables> tables,
        ILogger<TenantAccess>? logger = null, IOrgAccessProvider? organizationAccess = null)
    {
        _organizations = organizations;
        _organizationAccess = organizationAccess;
        _logger = logger ?? NullLogger<TenantAccess>.Instance;
        _rows = new TenantRows(tenants, gateways, tables, _logger);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<bool>> ValidateTenantAccess(Guid tenantId, string userId, CancellationToken ct = default)
    {
        if (!Guid.TryParse(userId, out var person))
            return Failure.From(TenantLookupLog<TenantAccess>.UserIdNotAnId(_logger, userId));

        var facts = await _rows.Facts(ct).ConfigureAwait(false);
        if (!facts.HasSucceeded(out var factsValue) || factsValue is not { } tenants)
            return facts.PassUp<bool>();

        // A tenant that does not exist or is not active is refused before the memberships are read: nobody may act in it.
        if (!TenantAccessRule.Allows(tenantId, tenants, [tenantId]))
            return Result<bool>.Succeeded(false);

        // Read now and never kept: a membership removed after a run was queued is a revoked one, and the run is judged on what the store says when it is judged.
        var memberships = await _rows.Read<UserTenantRow>(
            tables => tables.Memberships,
            query => query.Where("UserId", person).Where("IsCurrent", true).Where("IsDeleted", false),
            (_, reason) => TenantLookupLog<TenantAccess>.MembershipReadFailed(_logger, userId, reason),
            ct).ConfigureAwait(false);
        return memberships.HasSucceeded(out var membershipsValue) && membershipsValue is { } rows
            ? Result<bool>.Succeeded(TenantAccessRule.Allows(tenantId, tenants, rows.Select(row => row.TenantId).ToHashSet()))
            : memberships.PassUp<bool>();
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<bool>> ValidateOrganizationAccess(Guid tenantId, Guid organizationId, string userId, CancellationToken ct = default)
    {
        if (!Guid.TryParse(userId, out var person))
            return Failure.From(TenantLookupLog<TenantAccess>.UserIdNotAnId(_logger, userId));

        if (_organizationAccess is null)
            return Failure.From(TenantLookupLog<TenantAccess>.OperationNotAnswered(_logger, nameof(ValidateOrganizationAccess)));

        // The organization must exist, be this tenant's and be active; only then are the person's access rows asked for (FDW-1802).
        var organization = (await _organizations.Get(organizationId, ct).ConfigureAwait(false)).WhenAbsent(
            () => Failure.From(OrganizationLookupLog<TenantAccess>.OrganizationNotFound(_logger, organizationId)));
        if (!organization.HasSucceeded(out var organizationValue))
            return organization.PassUp<bool>();

        if (organizationValue is not { IsActive: true } found || found.TenantId != tenantId)
            return Result<bool>.Succeeded(false);

        var access = await _organizationAccess.Get(person, tenantId, organizationId, ct).ConfigureAwait(false);
        return !access.HasSucceeded(out var accessValue)
            ? access.PassUp<bool>()
            : Result<bool>.Succeeded(accessValue is { Count: > 0 });
    }
}
