using System;
using System.Security.Claims;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.SecretManagers.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Web.RestEndpoints.Security;

/// <summary>
/// What a route that takes a secret manager and key from a caller asks before it saves them: the reservation to the platform
/// administrator and the administrator the reference is recorded under (FDW-9223).
/// </summary>
/// <remarks>
/// One member for every such route (notifications, identities), so no route repeats the rule; the rule itself is
/// <see cref="SecretReferenceReservation"/>, which the connection routes also use.
/// </remarks>
public static class SecretReferenceRoute
{
    /// <summary>Decides whether the caller may leave the reference a request states, and which administrator it is recorded under.</summary>
    /// <param name="owner">The service the reference belongs to, for the message.</param>
    /// <param name="before">The stored reference, or <see langword="null"/> for a service that does not exist yet.</param>
    /// <param name="beforeStatedBy">The administrator the stored reference is recorded under, or <see langword="null"/> when none.</param>
    /// <param name="after">The reference the request leaves.</param>
    /// <param name="user">The caller.</param>
    /// <param name="roles">The platform's definition of a platform administrator.</param>
    /// <param name="logger">The endpoint's logger.</param>
    /// <returns>The administrator id to store with the reference, or the refusal.</returns>
    [ReturnsResultCodes(91010)]
    [ReturnsResultCodeRange(20002, 20003)]
    public static Result<Guid?> Admit(
        string owner,
        SecretReference? before,
        Guid? beforeStatedBy,
        SecretReference after,
        ClaimsPrincipal user,
        ISystemRoleConfiguration roles,
        ILogger logger)
    {
        return SecretReferenceReservation.Attest(
            owner, before, beforeStatedBy, after, IsPlatformAdministrator(user, roles), CallerId(user), logger);
    }

    /// <summary>
    /// Says whether the caller is a platform administrator: the one test the reservation of a secret reference makes (FDW-9223) and the one
    /// <see cref="PlatformAdministratorScope"/> decides the platform's scope by (FDW-9246), so the two never disagree.
    /// </summary>
    /// <param name="user">The caller.</param>
    /// <param name="roles">The platform's definition of a platform administrator.</param>
    /// <returns><see langword="true"/> when the caller holds the administrator role in the global tenant.</returns>
    public static bool IsPlatformAdministrator(ClaimsPrincipal user, ISystemRoleConfiguration roles)
    {
        return roles.IsPlatformAdmin(user);
    }

    /// <summary>The id of the caller, as the authentication context states it.</summary>
    /// <param name="user">The caller.</param>
    /// <returns>The caller's user id, or <see langword="null"/> when the context states none (FDW-9302).</returns>
    public static Guid? CallerId(ClaimsPrincipal user)
    {
        return Guid.TryParse(new ClaimsPrincipalAuthenticationContext(user).UserId, out var id) ? id : null;
    }
}
