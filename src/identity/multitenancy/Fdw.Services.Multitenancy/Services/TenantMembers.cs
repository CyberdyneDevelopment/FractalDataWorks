using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.MessageLogging;
using Fdw.Results;
using Fdw.Services.Authorization;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Fdw.Services.Multitenancy.Logging;
using Fdw.Services.Tenants;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Multitenancy;

// Who has access through a tenant or an organization, read a page at a time (FDW-8406).
internal sealed class TenantMembers : ITenantMembers
{
    private const string UserColumn = "UserId";

    private readonly IConfigurationGatewayProvider _gateways;
    private readonly Func<TenantTables> _tables;
    private readonly int _pageSize;
    private readonly TenantOrgAccessConfigurationProvider? _organizationAccess;
    private readonly ILogger<TenantMembers> _logger;

    internal TenantMembers(
        IConfigurationGatewayProvider gateways, Func<TenantTables> tables, int pageSize,
        TenantOrgAccessConfigurationProvider? organizationAccess, ILogger<TenantMembers>? logger = null)
    {
        _gateways = gateways;
        _tables = tables;
        _pageSize = pageSize;
        _organizationAccess = organizationAccess;
        _logger = logger ?? NullLogger<TenantMembers>.Instance;
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyList<Guid>>> OfTenant(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var tables = _tables();
        return Read(
            new ConfigurationRowReader(_gateways, tables.DataStoreName, tables.PathName, tables.Memberships, _logger.ForOwner<ConfigurationRowReader>()),
            Equal("TenantId", tenantId), current: true, tenantId, cancellationToken);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyList<Guid>>> OfOrganization(
        Guid tenantId, Guid organizationId, CancellationToken cancellationToken = default)
        => _organizationAccess is null
            ? Task.FromResult<Result<IReadOnlyList<Guid>>>(Failure.From(
                TenantMembersLog<TenantMembers>.OrganizationAccessNotRegistered(_logger, organizationId)))
            : Read(
                _organizationAccess.Rows(),
                new FilterGroup { Operator = LogicalOperator.And, Nodes = [Equal("TenantId", tenantId), Equal("OrgId", organizationId)] },
                current: false, organizationId, cancellationToken);

    private static FilterCondition Equal(string column, Guid value)
        => new() { PropertyName = column, Operator = FilterOperators.ByName("Equal"), Value = value };

    // One user may have several rows. Ordered by the user, so rows of one user that fall on two pages hide nobody else.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<Guid>>> Read(
        ConfigurationRowReader rows, IFilterNode condition, bool current, Guid ownerId, CancellationToken cancellationToken)
    {
        var people = new HashSet<Guid>();
        for (var skip = 0; ; skip += _pageSize)
        {
            var page = await rows.Page(condition, [UserColumn], skip, _pageSize, current, cancellationToken).ConfigureAwait(false);
            if (!page.HasSucceeded(out var read) || read is null)
                return page.PassUp<IReadOnlyList<Guid>>();

            foreach (var row in read)
            {
                if (row.Identifier(UserColumn) is not { } userId)
                    return Failure.From(TenantMembersLog<TenantMembers>.RowNamesNoUser(_logger, rows.ContainerName, ownerId));

                people.Add(userId);
            }

            if (read.Count < _pageSize)
                return Result<IReadOnlyList<Guid>>.Succeeded([.. people]);
        }
    }
}
