using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Authorization.Logging;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Authorization;

/// <summary>
/// Default implementation of <see cref="IPermissionHolders"/>.
/// </summary>
/// <remarks>
/// Reads the role catalogue and the assignments as the system, the way <see cref="UserPermissions"/> does: the people to tell are not the caller's to see, and
/// the global tenant's assignments are not visible from another tenant. The roles that count and the assignments that count are the ones
/// <see cref="UserPermissions"/> counts when it bakes a token.
/// </remarks>
public sealed class PermissionHolders : IPermissionHolders
{
    private readonly IRoleConfigurationProvider _roles;
    private readonly IPermissionConfigurationProvider _permissions;
    private readonly IRolePermissionConfigurationProvider _rolePermissions;
    private readonly IUserRoleConfigurationProvider _userRoles;
    private readonly ITenantProvider _tenants;
    private readonly TenantOrgAccessConfigurationProvider _organizationAccess;
    private readonly IAuthenticationContextAccessor _authContext;
    private readonly ILogger<PermissionHolders> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="PermissionHolders"/> class.
    /// </summary>
    /// <param name="roles">Reads the roles.</param>
    /// <param name="permissions">Reads the permissions.</param>
    /// <param name="rolePermissions">Reads what each role carries.</param>
    /// <param name="userRoles">Reads who holds each role.</param>
    /// <param name="tenants">Finds the global tenant.</param>
    /// <param name="organizationAccess">Reads what each organization grants its members (FDW-1593's access rows).</param>
    /// <param name="authContext">The accessor the system scope is opened on.</param>
    /// <param name="logger">The logger.</param>
    public PermissionHolders(
        IRoleConfigurationProvider roles,
        IPermissionConfigurationProvider permissions,
        IRolePermissionConfigurationProvider rolePermissions,
        IUserRoleConfigurationProvider userRoles,
        ITenantProvider tenants,
        TenantOrgAccessConfigurationProvider organizationAccess,
        IAuthenticationContextAccessor authContext,
        ILogger<PermissionHolders>? logger)
    {
        _roles = roles;
        _permissions = permissions;
        _rolePermissions = rolePermissions;
        _userRoles = userRoles;
        _tenants = tenants;
        _organizationAccess = organizationAccess;
        _authContext = authContext;
        _logger = logger ?? NullLogger<PermissionHolders>.Instance;
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IReadOnlyList<Guid>>> Get(string permissionName, Guid tenantId, CancellationToken cancellationToken = default)
    {
        using var systemScope = new SystemAuthenticationContextScope(_authContext);
        return await HoldersIn(permissionName, tenantId, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IReadOnlyList<Guid>>> GetOnPlatform(string permissionName, CancellationToken cancellationToken = default)
    {
        using var systemScope = new SystemAuthenticationContextScope(_authContext);

        var tenants = await _tenants.GetAllTenants(cancellationToken).ConfigureAwait(false);
        if (!tenants.IsSuccess || tenants.Value is null)
            return UpstreamFailure.Of(tenants, PermissionHoldersLog.ReadFailed(_logger, permissionName, "the tenants", tenants.CurrentMessage))
                .ToNewResult<IReadOnlyList<Guid>>();

        var marked = tenants.Value.Where(tenant => tenant.IsGlobal).ToList();
        return marked.Count == 1
            ? await HoldersIn(permissionName, marked[0].Id, cancellationToken).ConfigureAwait(false)
            : GenericResult<IReadOnlyList<Guid>>.Failure(PermissionHoldersLog.GlobalTenantNotSingle(_logger, permissionName, marked.Count));
    }

    /// <inheritdoc />
    public async Task<IGenericResult<IReadOnlyList<Guid>>> GetInOrganization(
        string permissionName, Guid tenantId, Guid organizationId, CancellationToken cancellationToken = default)
    {
        using var systemScope = new SystemAuthenticationContextScope(_authContext);

        var permissions = await _permissions.Get(ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (!permissions.IsSuccess || permissions.Value is null)
            return UpstreamFailure.Of(permissions, PermissionHoldersLog.ReadFailed(_logger, permissionName, "the permissions", permissions.CurrentMessage))
                .ToNewResult<IReadOnlyList<Guid>>();

        if (!permissions.Value.Any(candidate => string.Equals(candidate.Name, permissionName, StringComparison.OrdinalIgnoreCase)))
            return GenericResult<IReadOnlyList<Guid>>.Failure(PermissionHoldersLog.PermissionNotFound(_logger, permissionName));

        var rows = await _organizationAccess.Members(tenantId, organizationId, cancellationToken).ConfigureAwait(false);
        if (!rows.IsSuccess || rows.Value is null)
            return UpstreamFailure.Of(rows, PermissionHoldersLog.ReadFailed(_logger, permissionName, "the organization's access rows", rows.CurrentMessage))
                .ToNewResult<IReadOnlyList<Guid>>();

        // Why PermissionCoverage over each person's rows: a token that names the organization carries those rows' permission names, and enforcement asks
        // PermissionCoverage.Covers over them, so a row that grants `resource:*` counts for `resource:write` here as it does at the endpoint.
        var people = rows.Value
            .Where(row => row.TenantId == tenantId && row.OrgId == organizationId)
            .GroupBy(row => row.UserId)
            .Where(person => PermissionCoverage.Covers(person.Select(row => row.PermissionName), permissionName))
            .Select(person => person.Key)
            .ToList();

        PermissionHoldersLog.OrganizationHoldersResolved(_logger, people.Count, permissionName, organizationId.ToString("D"), tenantId.ToString("D"));
        return GenericResult<IReadOnlyList<Guid>>.Success(people);
    }

    private async Task<IGenericResult<IReadOnlyList<Guid>>> HoldersIn(string permissionName, Guid tenantId, CancellationToken cancellationToken)
    {
        var roleIds = await RolesCarrying(permissionName, tenantId, cancellationToken).ConfigureAwait(false);
        if (!roleIds.IsSuccess || roleIds.Value is null)
            return roleIds.ToNewResult<IReadOnlyList<Guid>>();

        var carrying = roleIds.Value;
        var now = DateTimeOffset.UtcNow;
        var assignments = await _userRoles.Find<UserRoleImplementationConfiguration>(
            assignment => carrying.Contains(assignment.RoleId) && assignment.TenantId == tenantId
                && assignment.IsCurrent && !assignment.IsDeleted
                && (assignment.ExpiresAt is null || assignment.ExpiresAt > now),
            cancellationToken).ConfigureAwait(false);
        if (!assignments.IsSuccess || assignments.Value is null)
            return UpstreamFailure.Of(assignments, PermissionHoldersLog.ReadFailed(_logger, permissionName, "the role assignments", assignments.CurrentMessage))
                .ToNewResult<IReadOnlyList<Guid>>();

        // Why only the subjects that parse: a person's subject is their Guid, a service identity's is the name it was declared with, and a service is not
        // someone to tell.
        var people = assignments.Value
            .Select(assignment => Guid.TryParse(assignment.UserId, out var person) ? person : (Guid?)null)
            .OfType<Guid>()
            .Distinct()
            .ToList();

        PermissionHoldersLog.HoldersResolved(_logger, people.Count, permissionName, tenantId.ToString("D"));
        return GenericResult<IReadOnlyList<Guid>>.Success(people);
    }

    // Every read here states WithoutFilledMembers (FDW-7341): the answer is who holds a permission, no text of a role or permission is shown, and a read that filled
    // would ask for a description language this service has no caller to state.
    // The roles that count in the tenant: a platform role counts anywhere, a tenant's own role only in its tenant.
    private async Task<IGenericResult<HashSet<Guid>>> RolesCarrying(string permissionName, Guid tenantId, CancellationToken cancellationToken)
    {
        var permissions = await _permissions.Get(ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (!permissions.IsSuccess || permissions.Value is null)
            return UpstreamFailure.Of(permissions, PermissionHoldersLog.ReadFailed(_logger, permissionName, "the permissions", permissions.CurrentMessage))
                .ToNewResult<HashSet<Guid>>();

        var permission = permissions.Value.FirstOrDefault(candidate => string.Equals(candidate.Name, permissionName, StringComparison.OrdinalIgnoreCase));
        if (permission is null)
            return GenericResult<HashSet<Guid>>.Failure(PermissionHoldersLog.PermissionNotFound(_logger, permissionName));

        var roles = await _roles.Get(ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (!roles.IsSuccess || roles.Value is null)
            return UpstreamFailure.Of(roles, PermissionHoldersLog.ReadFailed(_logger, permissionName, "the roles", roles.CurrentMessage))
                .ToNewResult<HashSet<Guid>>();

        var grants = await _rolePermissions.Get(ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        if (!grants.IsSuccess || grants.Value is null)
            return UpstreamFailure.Of(grants, PermissionHoldersLog.ReadFailed(_logger, permissionName, "what the roles carry", grants.CurrentMessage))
                .ToNewResult<HashSet<Guid>>();

        // Why PermissionCoverage and not the permission's id: enforcement asks PermissionCoverage.Covers over the names a token carries, so a role
        // that carries `resource:*` passes the endpoint's check for `resource:read`. The lookup must agree with it.
        var namesById = permissions.Value.ToLookup(candidate => candidate.Id, candidate => candidate.Name);
        var carrying = roles.Value
            .Where(role => !role.IsTenantScoped || role.TenantId == tenantId)
            .Where(role => PermissionCoverage.Covers(
                RoleOwnedGrants.Of(role, grants.Value, _logger).SelectMany(grant => namesById[grant.PermissionId]),
                permissionName))
            .Select(role => role.Id)
            .ToHashSet();
        return GenericResult<HashSet<Guid>>.Success(carrying);
    }
}
