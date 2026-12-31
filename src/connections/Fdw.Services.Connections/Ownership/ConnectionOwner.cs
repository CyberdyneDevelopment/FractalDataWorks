using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Connections.Logging;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Connections;

/// <summary>Decides whether the caller may give a connection to an organization, or to its tenant as a whole (FDW-10001).</summary>
/// <remarks>
/// The caller holds the right to write connections where the connection goes, and, when it moves, also where it is: a person who may change the connections of one organization cannot take
/// a connection from another, and cannot open one to the whole tenant. The organization is one of the connection's own tenant and is active.
/// </remarks>
public sealed class ConnectionOwner
{
    private const string WriteRight = "connections:write";

    private readonly IScopeAuthority _authority;
    private readonly IOrganizationScope _scope;
    private readonly IOrganizationConfigurationProvider _organizations;
    private readonly ILogger<ConnectionOwner> _logger;

    /// <summary>Initializes a new instance of the <see cref="ConnectionOwner"/> class.</summary>
    /// <param name="authority">Says whether the caller holds a right in a tenant or an organization.</param>
    /// <param name="scope">Checks the caller's right at an organization and reads its tenant.</param>
    /// <param name="organizations">Reads an organization.</param>
    /// <param name="logger">The logger.</param>
    public ConnectionOwner(IScopeAuthority authority, IOrganizationScope scope, IOrganizationConfigurationProvider organizations, ILogger<ConnectionOwner>? logger = null)
    {
        _authority = authority;
        _scope = scope;
        _organizations = organizations;
        _logger = logger ?? NullLogger<ConnectionOwner>.Instance;
    }

    /// <summary>Decides whether a new connection may belong to an organization.</summary>
    /// <param name="connectionName">The connection.</param>
    /// <param name="tenantId">The tenant the connection is made in.</param>
    /// <param name="organizationId">The organization.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success; otherwise the reason it may not.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> MayMakeIn(string connectionName, Guid tenantId, Guid organizationId, CancellationToken cancellationToken = default)
    {
        var tenant = await _scope.TenantOf(WriteRight, organizationId, cancellationToken).ConfigureAwait(false);
        if (!tenant.HasSucceeded(out var tenantValue))
            return tenant.PassUp();

        if (tenantValue != tenantId)
            return Failure.From(ConnectionOwnerLog<ConnectionOwner>.OrganizationOfAnotherTenant(_logger, connectionName, organizationId, tenantValue, tenantId));

        var organization = (await _organizations.Get(organizationId, cancellationToken).ConfigureAwait(false)).WhenAbsent(
            () => Failure.From(ConnectionOwnerLog<ConnectionOwner>.OrganizationNotFound(_logger, connectionName, organizationId)));
        if (!organization.HasSucceeded(out var organizationValue))
            return organization.PassUp();

        if (!organizationValue!.IsActive)
            return Failure.From(ConnectionOwnerLog<ConnectionOwner>.OrganizationNotActive(_logger, connectionName, organizationId));

        ConnectionOwnerLog<ConnectionOwner>.OwnerAdmitted(_logger, connectionName, organizationId);
        return Result.Succeeded();
    }

    /// <summary>Decides whether a connection may move from where it is to an organization, or to its tenant as a whole.</summary>
    /// <param name="connectionName">The connection.</param>
    /// <param name="tenantId">The connection's tenant.</param>
    /// <param name="from">The organization it belongs to; null when it belongs to the tenant as a whole.</param>
    /// <param name="to">The organization it goes to; null when it goes to the tenant as a whole.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success; otherwise the reason it may not.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> MayMove(string connectionName, Guid tenantId, Guid? from, Guid? to, CancellationToken cancellationToken = default)
    {
        var leaving = await _authority.May(WriteRight, new ThingScope(tenantId, from), cancellationToken).ConfigureAwait(false);
        if (!leaving.IsSuccess)
            return leaving;

        if (to is { } organizationId)
            return await MayMakeIn(connectionName, tenantId, organizationId, cancellationToken).ConfigureAwait(false);

        var opened = await _authority.May(WriteRight, new ThingScope(tenantId, null), cancellationToken).ConfigureAwait(false);
        if (opened.IsSuccess)
            ConnectionOwnerLog<ConnectionOwner>.OwnerAdmitted(_logger, connectionName, null);

        return opened;
    }
}
