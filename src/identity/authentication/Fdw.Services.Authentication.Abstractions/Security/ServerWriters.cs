using System;
using System.Globalization;
using System.Linq;
using Fdw.Claims.Abstractions;

namespace Fdw.Services.Authentication.Abstractions.Security;

/// <summary>
/// Who may write a row that is in force for the whole server (FDW-8232): a caller acting in the global tenant, or a system context that works for no
/// tenant. The same callers the database lets write a shared row (<c>security.fn_TenantWriteFilter</c>, <c>security.fn_SharedWriteFilter</c>); a caller
/// acting in a named tenant writes rows of that tenant only.
/// </summary>
public static class ServerWriters
{
    /// <summary>Says whether <paramref name="caller"/> may write a row for the whole server.</summary>
    /// <param name="caller">The caller of the current flow, or <see langword="null"/> when none is established.</param>
    /// <returns><see langword="true"/> for a caller acting in the global tenant or a system context that works for no tenant.</returns>
    public static bool May(IAuthenticationContext? caller) =>
        caller is { IsSystemContext: true, ActiveTenantId: null } || ActsInGlobalTenant(caller);

    /// <summary>Says whether <paramref name="caller"/> administers the platform, for a server row only a platform administrator writes (FDW-8429).</summary>
    /// <param name="caller">The caller of the current flow, or <see langword="null"/> when none is established.</param>
    /// <param name="adminRoleName">The host's administrator role (<see cref="ISystemRoleConfiguration.AdminRoleName"/>).</param>
    /// <returns><see langword="true"/> for a system context that works for no tenant, and for a caller acting in the global tenant who holds the role.</returns>
    public static bool AdministersPlatform(IAuthenticationContext? caller, string adminRoleName) =>
        caller is { IsSystemContext: true, ActiveTenantId: null }
        || (ActsInGlobalTenant(caller) && caller!.Roles.Contains(adminRoleName, StringComparer.OrdinalIgnoreCase));

    /// <summary>Says whether <paramref name="caller"/> acts in the global tenant.</summary>
    /// <param name="caller">The caller of the current flow, or <see langword="null"/>.</param>
    /// <returns>
    /// <see langword="true"/> when the caller's token carries the <c>globalTenant</c> claim, which is issued only on a token for the global tenant: an
    /// administrator who switches into a named tenant gets a token without it.
    /// </returns>
    public static bool ActsInGlobalTenant(IAuthenticationContext? caller) =>
        caller is { IsSystemContext: false }
        && caller.Claims.TryGetValue(ClaimDefinitions.globalTenant.Name, out var claim)
        && string.Equals(Convert.ToString(claim, CultureInfo.InvariantCulture), "true", StringComparison.OrdinalIgnoreCase);
}
