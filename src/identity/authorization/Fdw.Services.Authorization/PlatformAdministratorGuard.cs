using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Authorization.Logging;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Authorization;

/// <summary>
/// Refuses a change that would leave the platform with no administrator.
/// </summary>
/// <remarks>
/// A platform administrator is a current, unexpired assignment of the administrator role (named by
/// <see cref="ISystemRoleConfiguration.AdminRoleName"/>) in the one tenant marked global. The global tenant is read from the
/// tenant store, never named here. Any other holder counts, including a service identity.
/// </remarks>
public sealed class PlatformAdministratorGuard : IPlatformAdministratorGuard
{
    private readonly ISystemRoleConfiguration _systemRoles;
    private readonly ITenantProvider _tenants;
    private readonly IRoleConfigurationProvider _roles;
    private readonly IUserRoleConfigurationProvider _userRoles;
    private readonly ILogger<PlatformAdministratorGuard> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="PlatformAdministratorGuard"/> class.
    /// </summary>
    /// <param name="systemRoles">Names the administrator role.</param>
    /// <param name="tenants">Finds the global tenant.</param>
    /// <param name="roles">Resolves the administrator role by name.</param>
    /// <param name="userRoles">Lists who holds it.</param>
    /// <param name="logger">The logger.</param>
    public PlatformAdministratorGuard(ISystemRoleConfiguration systemRoles, ITenantProvider tenants,
        IRoleConfigurationProvider roles, IUserRoleConfigurationProvider userRoles,
        ILogger<PlatformAdministratorGuard>? logger)
    {
        _systemRoles = systemRoles;
        _tenants = tenants;
        _roles = roles;
        _userRoles = userRoles;
        _logger = logger ?? NullLogger<PlatformAdministratorGuard>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> CanRemove(Guid userId, string roleName, Guid tenantId, CancellationToken cancellationToken = default)
    {
        if (!IsAdministratorRole(roleName))
            return Result.Succeeded();

        var global = await Global(cancellationToken).ConfigureAwait(false);
        if (!global.HasSucceeded(out var globalValue))
            return global.PassUp();
        if (globalValue != tenantId)
            return Result.Succeeded();

        var held = await Holders(roleName, globalValue, cancellationToken).ConfigureAwait(false);
        if (!held.HasSucceeded(out var heldValue) || heldValue is null)
            return held.PassUp();

        if (!heldValue.Any(holder => IsUser(holder, userId)))
            return Result.Succeeded();

        var remaining = heldValue.Count(holder => !IsUser(holder, userId));
        if (remaining == 0)
            return Failure.From(PlatformAdministratorGuardLog<PlatformAdministratorGuard>.LastAdministrator(_logger, roleName, userId.ToString()));

        PlatformAdministratorGuardLog<PlatformAdministratorGuard>.AdministratorRemains(_logger, roleName, userId.ToString(), remaining);
        return Result.Succeeded();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> CanDeleteRole(string roleName, CancellationToken cancellationToken = default)
    {
        if (!IsAdministratorRole(roleName))
            return Result.Succeeded();

        var global = await Global(cancellationToken).ConfigureAwait(false);
        if (!global.HasSucceeded(out var globalValue))
            return global.PassUp();

        var held = await Holders(roleName, globalValue, cancellationToken).ConfigureAwait(false);
        if (!held.HasSucceeded(out var heldValue) || heldValue is null)
            return held.PassUp();

        return heldValue.Count == 0
            ? Result.Succeeded()
            : Failure.From(PlatformAdministratorGuardLog<PlatformAdministratorGuard>.AdministratorRoleHeld(_logger, roleName, heldValue.Count));
    }

    private bool IsAdministratorRole(string roleName)
        => string.Equals(roleName, _systemRoles.AdminRoleName, StringComparison.OrdinalIgnoreCase);

    // The holder's UserId is text; a user's subject is their Guid in any spelling, a service identity's is a name.
    private static bool IsUser(UserRoleImplementationConfiguration holder, Guid userId)
        => Guid.TryParse(holder.UserId, out var held) && held == userId;

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<Guid>> Global(CancellationToken cancellationToken)
    {
        var all = await _tenants.Get(cancellationToken).ConfigureAwait(false);
        // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
        if (all.IsCancelled)
            return all.PassUp<Guid>();

        if (!all.HasSucceeded(out var allValue) || allValue is null)
            return UpstreamFailure.Of(all.WithoutValue(), PlatformAdministratorGuardLog<PlatformAdministratorGuard>.ReadFailed(_logger, "the tenants", all.CurrentMessage)).PassUp<Guid>();

        var marked = allValue.Where(tenant => tenant.IsGlobal).ToList();
        return marked.Count == 1
            ? Result<Guid>.Succeeded(marked[0].Id)
            : Failure.From(PlatformAdministratorGuardLog<PlatformAdministratorGuard>.GlobalTenantNotSingle(_logger, marked.Count));
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<UserRoleImplementationConfiguration>>> Holders(
        string roleName, Guid globalTenantId, CancellationToken cancellationToken)
    {
        var role = await _roles.Get(roleName, cancellationToken).ConfigureAwait(false);
        // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
        if (role.IsCancelled)
            return role.PassUp<IReadOnlyList<UserRoleImplementationConfiguration>>();

        if (!role.HasSucceeded(out var roleValue))
            return role.Caused(PlatformAdministratorGuardLog<PlatformAdministratorGuard>.ReadFailed(_logger, "the role", role.CurrentMessage)).WithoutValue()
                .PassUp<IReadOnlyList<UserRoleImplementationConfiguration>>();
        if (roleValue is null)
            return Failure.From(PlatformAdministratorGuardLog<PlatformAdministratorGuard>.RoleNotFound(_logger, roleName));

        var roleId = roleValue.Id;
        var now = DateTimeOffset.UtcNow;
        var found = await _userRoles.Find<UserRoleImplementationConfiguration>(
            assignment => assignment.RoleId == roleId && assignment.TenantId == globalTenantId
                && assignment.IsCurrent && !assignment.IsDeleted
                && (assignment.ExpiresAt is null || assignment.ExpiresAt > now),
            cancellationToken).ConfigureAwait(false);
        // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
        if (found.IsCancelled)
            return found.PassUp<IReadOnlyList<UserRoleImplementationConfiguration>>();

        if (!found.HasSucceeded(out var foundValue) || foundValue is null)
            return UpstreamFailure.Of(found.WithoutValue(), PlatformAdministratorGuardLog<PlatformAdministratorGuard>.ReadFailed(_logger, "the administrators", found.CurrentMessage))
                .PassUp<IReadOnlyList<UserRoleImplementationConfiguration>>();

        return Result<IReadOnlyList<UserRoleImplementationConfiguration>>.Succeeded(foundValue.ToList());
    }
}
