using System;
using System.Security.Claims;
using Fdw.Services.Authentication.Abstractions.Security;
using Microsoft.Extensions.Logging;

namespace Fdw.Web.RestEndpoints.Security;

/// <summary>
/// Decides whether a route reads and writes the platform's own rows: in the platform's scope for a platform administrator, in the caller's own session for
/// every other caller (FDW-9246).
/// </summary>
/// <remarks>
/// <para>
/// The rows the platform seeds (its secret managers, among others) belong to the system tenant, which the tenant row policy (<c>security.fn_TenantFilter</c>)
/// shows to the system context only. A route that only a platform administrator may use, and whose subject is those rows, reads and writes them in the
/// platform's scope (<see cref="SystemAuthenticationContextScope"/>) for the length of the work it does on them.
/// </para>
/// <para>
/// The decision is the one test the reservation of a secret reference makes (<see cref="SecretReferenceRoute.IsPlatformAdministrator"/>), so a caller is a
/// platform administrator for both or for neither. No fallback: a caller who is not a platform administrator keeps its own session and the row policy decides
/// what it reads; it is never given the platform's answer.
/// </para>
/// </remarks>
public static class PlatformAdministratorScope
{
    /// <summary>Enters the platform's scope when the caller is a platform administrator.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="route">The route that asks, for the log.</param>
    /// <param name="user">The caller.</param>
    /// <param name="roles">The platform's definition of a platform administrator.</param>
    /// <param name="accessor">The ambient accessor the platform's scope is set on and restored after.</param>
    /// <param name="logger">The route's logger; the decision is logged at Trace.</param>
    /// <returns>
    /// The entered scope, which the route disposes when its work on the platform's rows ends; or <see langword="null"/> when the caller is not a platform
    /// administrator and the route works in the caller's own session.
    /// </returns>
    public static SystemAuthenticationContextScope? Enter<TOwner>(
        string route,
        ClaimsPrincipal user,
        ISystemRoleConfiguration roles,
        IAuthenticationContextAccessor accessor,
        ILogger<TOwner> logger)
    {
        if (!SecretReferenceRoute.IsPlatformAdministrator(user, roles))
        {
            SecurityEndpointLog<TOwner>.CallerScopeKept(logger, route);
            return null;
        }

        SecurityEndpointLog<TOwner>.PlatformScopeEntered(logger, route);
        return new SystemAuthenticationContextScope(accessor);
    }

    /// <summary>Enters the platform's scope working for the tenant that owns the rows a write changes, so the rows it writes stay that tenant's.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="route">The route that writes, for the log.</param>
    /// <param name="accessor">The ambient accessor the scope is set on and restored after.</param>
    /// <param name="owner">The tenant the changed row belongs to, read from the row itself.</param>
    /// <param name="logger">The route's logger; the decision is logged at Trace.</param>
    /// <returns>The entered scope, which the route disposes when the write ends.</returns>
    /// <remarks>
    /// Only for a route that <see cref="Enter"/> put in the platform's scope: a write in a scope that states no tenant stamps its new rows with the default
    /// tenant, whose rows every tenant reads, so a platform administrator's change of a system-tenant row is written for the system tenant.
    /// </remarks>
    public static SystemAuthenticationContextScope EnterOwnedBy<TOwner>(string route, IAuthenticationContextAccessor accessor, Guid owner, ILogger<TOwner> logger)
    {
        SecurityEndpointLog<TOwner>.PlatformScopeOwnedBy(logger, route, owner);
        return new SystemAuthenticationContextScope(accessor, owner);
    }
}
