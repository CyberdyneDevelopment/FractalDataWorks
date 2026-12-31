using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Abstractions;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Authorization.Logging;
using Fdw.Services.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Authorization;

/// <summary>
/// Default <see cref="IRoleGrants"/> — expands role names to permission names through the
/// same <c>authz.Role</c> / <c>authz.RolePermission</c> / <c>authz.Permission</c> catalogue that
/// <see cref="UserPermissions"/> reads for the user path.
/// </summary>
public sealed class RoleGrants : IRoleGrants
{
    private readonly IRoleConfigurationProvider _roleProvider;
    private readonly IPermissionConfigurationProvider _permissionProvider;
    private readonly IRolePermissionConfigurationProvider _rolePermissionProvider;
    private readonly IAuthenticationContextAccessor _authContextAccessor;
    private readonly ILogger<RoleGrants> _logger;

    /// <summary>Initializes a new instance of the <see cref="RoleGrants"/> class.</summary>
    /// <param name="roleProvider">Reads the role catalogue.</param>
    /// <param name="permissionProvider">Reads the permission catalogue.</param>
    /// <param name="rolePermissionProvider">Reads the role/permission junction.</param>
    /// <param name="authContextAccessor">Establishes context for trusted JWT role expansion.</param>
    /// <param name="logger">Optional logger.</param>
    public RoleGrants(
        IRoleConfigurationProvider roleProvider,
        IPermissionConfigurationProvider permissionProvider,
        IRolePermissionConfigurationProvider rolePermissionProvider,
        IAuthenticationContextAccessor authContextAccessor,
        ILogger<RoleGrants>? logger)
    {
        _roleProvider = roleProvider;
        _permissionProvider = permissionProvider;
        _rolePermissionProvider = rolePermissionProvider;
        _authContextAccessor = authContextAccessor;
        _logger = logger ?? NullLogger<RoleGrants>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyCollection<string>>> Get(
        IReadOnlyList<string> roleNames,
        CancellationToken cancellationToken = default)
    {
        if (roleNames is null || roleNames.Count == 0)
            return Failure.From(AuthorizationLog<RoleGrants>.RoleExpansionNamesRequired(_logger));

        using var systemScope = new SystemAuthenticationContextScope(_authContextAccessor);

        // Each read states WithoutFilledMembers (FDW-7341): the grants are expanded to permission names, no description is shown, and nothing read is saved.
        // No rows is a None, refused: the grants cannot be expanded, as when 1.x read a null (FDW-8934). A failure or a cancel is passed up whole.
        var allRoles = (await _roleProvider.Get(ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false))
            .WhenAbsent(() => Failure.From(AuthorizationLog<RoleGrants>.RoleProviderQueryFailed(_logger)));
        if (!allRoles.HasSucceeded(out var allRolesValue) || allRolesValue is null)
            return allRoles.PassUp<IReadOnlyCollection<string>>();

        var allPermissions = (await _permissionProvider.Get(ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false))
            .WhenAbsent(() => Failure.From(AuthorizationLog<RoleGrants>.PermissionProviderQueryFailed(_logger)));
        if (!allPermissions.HasSucceeded(out var allPermissionsValue) || allPermissionsValue is null)
            return allPermissions.PassUp<IReadOnlyCollection<string>>();

        var allRolePermissions = (await _rolePermissionProvider.Get(ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false))
            .WhenAbsent(() => Failure.From(AuthorizationLog<RoleGrants>.RolePermissionProviderQueryFailed(_logger)));
        if (!allRolePermissions.HasSucceeded(out var allRolePermissionsValue) || allRolePermissionsValue is null)
            return allRolePermissions.PassUp<IReadOnlyCollection<string>>();

        var permissions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var roleName in roleNames)
        {
            var role = allRolesValue.FirstOrDefault(
                r => string.Equals(r.Name, roleName, StringComparison.OrdinalIgnoreCase));

            if (role is null)
                return Failure.From(AuthorizationLog<RoleGrants>.RoleNameUnknown(_logger, roleName));

            foreach (var rolePermission in RoleOwnedGrants.Of(role, allRolePermissionsValue, _logger))
            {
                var permission = allPermissionsValue.FirstOrDefault(p => p.Id == rolePermission.PermissionId);
                if (permission is null)
                    return Failure.From(AuthorizationLog<RoleGrants>.RolePermissionUnresolved(
                            _logger, role.Name, rolePermission.PermissionId.ToString()));

                permissions.Add(permission.Name);
            }
        }

        AuthorizationLog<RoleGrants>.RolePermissionsExpanded(
            _logger, roleNames.Count, permissions.Count, string.Join(", ", roleNames));

        return Result<IReadOnlyCollection<string>>.Succeeded(permissions);
    }
}
