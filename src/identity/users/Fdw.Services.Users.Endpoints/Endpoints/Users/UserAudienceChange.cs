using System;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.TokenManagers.Abstractions;
using Fdw.Services.Users.Abstractions;
using Fdw.Services.Users.Configuration;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Users.Endpoints;

/// <summary>What the two audience routes share (FDW-8366): who may change a user's audience, and the change with its record.</summary>
internal static class UserAudienceChange
{
    private const string UserItemKind = "User";

    /// <summary>
    /// Refuses, before anything is read, a caller who can change no audience: one who is not a platform administrator, unless the host lets
    /// a tenant's administrator use its own tenant (FDW-8386). An audience says which tenant a user's credentials serve, so a tenant's
    /// administrator could otherwise point one of its users at another tenant.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="roles">Answers what the caller holds.</param>
    /// <param name="policy">Who besides a platform administrator may change an audience.</param>
    /// <param name="caller">The calling principal.</param>
    /// <param name="idOrName">The user the change is for.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>Success for a caller whose change is decided on the user; otherwise the refusal.</returns>
    [ReturnsResultCodes(100013)]
    internal static Result Admit<TOwner>(
        ISystemRoleConfiguration roles, UserAudiencePolicy policy, ClaimsPrincipal caller, string idOrName, ILogger<TOwner> logger)
        => policy.TenantAdministratorsSetOwnAudience || roles.IsPlatformAdmin(caller)
            ? Result.Succeeded()
            : Failure.From(UserEndpointLog<TOwner>.UserAudienceForbidden(logger, idOrName));

    /// <summary>
    /// Reads the user and decides the change on it, before the tenant given is looked up, so that a refused caller does not learn whether
    /// that tenant exists.
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="users">The users.</param>
    /// <param name="roles">Answers what the caller holds.</param>
    /// <param name="caller">The calling principal, whom <see cref="Admit"/> admitted.</param>
    /// <param name="idOrName">The user's id or username.</param>
    /// <param name="audience">The tenant the user is to serve, or null for none.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The user the caller may make this change to; otherwise the reason it may not.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<IUserImplementationConfiguration>> Permitted<TOwner>(
        IUserConfigurationProvider users, ISystemRoleConfiguration roles, ClaimsPrincipal caller, string idOrName, Guid? audience, ILogger<TOwner> logger,
        CancellationToken cancellationToken)
    {
        var found = await UserRouteTarget.Resolve(users, caller, idOrName, logger, cancellationToken).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue))
            return found;

        if (foundValue is not { } user)
            return Failure.From(UserEndpointLog<TOwner>.UserAudienceUserNotFound(logger, idOrName));

        return MayChange(roles, caller, user, audience)
            ? found
            : Failure.From(UserEndpointLog<TOwner>.UserAudienceForbidden(logger, idOrName));
    }

    /// <summary>Stores a user's audience, ends the sign-ins the user already has, and records the change.</summary>
    /// <remarks>
    /// A token or a session keeps the audience it was given, so without this it would keep one that was cleared or replaced. Revoking a
    /// role ends the user's sign-ins for the same reason (FDW-875). An API key is not ended: its owner is read on each request.
    /// </remarks>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="users">The users.</param>
    /// <param name="revocations">Ends the user's sign-ins.</param>
    /// <param name="audit">The administrative audit.</param>
    /// <param name="roles">Answers what the caller holds.</param>
    /// <param name="caller">The calling principal, whom <see cref="Permitted"/> permitted.</param>
    /// <param name="userId">The id of the user <see cref="Permitted"/> answered.</param>
    /// <param name="idOrName">The user's id or username, as the caller gave it.</param>
    /// <param name="audience">The tenant the user serves, or null for none.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// Success when the change is stored and recorded and the sign-ins are ended; otherwise what failed. A change that is stored stays, and
    /// a failure after it is the one that failed, with a message that says the change is stored and what sending the request again does
    /// (FDW-8504). When the sign-ins are neither ended nor recorded, it holds both failures, the revocation store's first.
    /// </returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result> Apply<TOwner>(
        IUserConfigurationProvider users, ITokenRevocationStore revocations, IAdministrativeAudit audit, ISystemRoleConfiguration roles,
        ClaimsPrincipal caller, Guid userId, string idOrName, Guid? audience, ILogger<TOwner> logger, CancellationToken cancellationToken)
    {
        // Decided again on the user as stored now: the one Permitted read may be old, and its audience may since have become another
        // tenant's, which a tenant's administrator may not replace. What is recorded as the old value is the stored one too.
        Guid? before = null;
        var stored = await users.Change(
            userId,
            user =>
            {
                if (!MayChange(roles, caller, user, audience))
                    return Failure.From(UserEndpointLog<TOwner>.UserAudienceForbidden(logger, idOrName));

                before = user.AudienceTenantId;
                user.AudienceTenantId = audience;
                return Result.Succeeded();
            },
            cancellationToken).ConfigureAwait(false);
        if (!stored.HasSucceeded(out _))
            return stored.PassUp();

        // After the store, so no sign-in made in between keeps the old audience. On every change, whatever the audience was: after a
        // failure here the new one is already stored, and the same request sent again must still end them.
        var ended = await revocations.RevokeAll(userId, DateTimeOffset.UtcNow, cancellationToken).ConfigureAwait(false);

        // Recorded even when they are not ended: the change is stored, and a later record would give the new audience as the old one.
        var recorded = await audit.Record(
            new AdministrativeChangeEntry(
                audience is null ? "UserAudienceCleared" : "UserAudienceSet", UserItemKind, userId.ToString(),
                AdministrativeLevels.ByName("Platform"), null, before?.ToString(), audience?.ToString(), null),
            cancellationToken).ConfigureAwait(false);
        if (!ended.IsSuccess)
        {
            return recorded.IsSuccess
                ? ended.Caused(UserEndpointLog<TOwner>.UserAudienceSignInsNotEnded(logger, idOrName, ended.CurrentMessage))
                : Failure.Combine([ended, recorded.Caused(UserEndpointLog<TOwner>.UserAudienceSignInsNotEndedNorAudited(logger, idOrName, ended.CurrentMessage, recorded.CurrentMessage))]);
        }

        if (!recorded.IsSuccess)
            return recorded.Caused(UserEndpointLog<TOwner>.UserAudienceNotAudited(logger, idOrName, recorded.CurrentMessage));

        UserEndpointLog<TOwner>.UserAudienceChanged(logger, idOrName);
        return Result.Succeeded();
    }

    private static bool MayChange(
        ISystemRoleConfiguration roles, ClaimsPrincipal caller, IUserImplementationConfiguration user, Guid? audience)
        => roles.IsPlatformAdmin(caller) || UsesOwnTenant(roles, caller, user, audience);

    // A tenant's administrator, of the tenant the user is homed in, moving the user between that tenant and no audience. An audience that is
    // another tenant is a platform administrator's, so it is neither replaced nor cleared here.
    private static bool UsesOwnTenant(
        ISystemRoleConfiguration roles, ClaimsPrincipal caller, IUserImplementationConfiguration user, Guid? audience)
        => AccountAuthority.Administers(caller, user, roles)
            && (audience is null || audience == user.TenantId)
            && (user.AudienceTenantId is null || user.AudienceTenantId == user.TenantId);
}
