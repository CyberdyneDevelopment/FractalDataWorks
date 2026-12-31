using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.TokenManagers.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Authorization.Endpoints;

/// <summary>
/// Ends the live sessions of everyone who holds a role, after something changed what that role grants.
/// </summary>
/// <remarks>
/// A token carries the permissions it was issued with until it expires. Revoking one user's role
/// already ends that user's sessions (FDW-875). Deleting the role, or replacing its permissions,
/// changes what every holder may do in the same way, so their sessions end too. Each holder's next
/// sign-in reads the change. Holders are the current, non-deleted assignments of the role.
/// </remarks>
internal static class RoleHolderSessions
{
    /// <summary>Ends the sessions of every current holder of the role.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result> End(
        IUserRoleConfigurationProvider userRoles,
        ITokenRevocationStore revocations,
        Guid roleId,
        string roleName,
        ILogger<SetRolePermissionsEndpointBase> logger,
        CancellationToken ct)
    {
        var holders = await Holders(userRoles, roleId, roleName, logger, ct).ConfigureAwait(false);
        if (!holders.HasSucceeded(out var holdersValue)) return holders.PassUp();

        return await End(revocations, holdersValue!, roleName, logger, ct).ConfigureAwait(false);
    }

    /// <summary>Reads who holds the role now: the person (or service identity) of each current, non-deleted assignment, each once.</summary>
    /// <remarks>
    /// Read apart from <see cref="End{TOwner}(ITokenRevocationStore, IReadOnlyList{string}, string, ILogger{TOwner}, CancellationToken)"/> for a change that
    /// removes the assignments themselves: deleting a role removes them with it (FDW-5222), so its holders are read before the delete.
    /// </remarks>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<IReadOnlyList<string>>> Holders<TOwner>(
        IUserRoleConfigurationProvider userRoles,
        Guid roleId,
        string roleName,
        ILogger<TOwner> logger,
        CancellationToken ct)
    {
        var holders = await userRoles
            .Find<IUserRoleImplementationConfiguration>(ur => ur.RoleId == roleId && ur.IsCurrent && !ur.IsDeleted, ct)
            .ConfigureAwait(false);
        if (!holders.HasSucceeded(out var holdersValue))
            return holders.Caused(AuthorizationEndpointLog<TOwner>.RoleHoldersUnreadable(logger, roleName)).WithoutValue().PassUp<IReadOnlyList<string>>();
        if (holdersValue is null)
            return Failure.From(AuthorizationEndpointLog<TOwner>.RoleHoldersUnreadable(logger, roleName));

        return Result<IReadOnlyList<string>>.Succeeded([.. holdersValue.Select(h => h.UserId).Distinct(StringComparer.OrdinalIgnoreCase)]);
    }

    /// <summary>Ends the sessions of the holders already read.</summary>
    /// <remarks>A failure holds the revocation store's own for each holder it failed for, each with a message naming that holder.</remarks>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result> End<TOwner>(
        ITokenRevocationStore revocations,
        IReadOnlyList<string> holderIds,
        string roleName,
        ILogger<TOwner> logger,
        CancellationToken ct)
    {
        var revokedAt = DateTimeOffset.UtcNow;

        // Every holder is attempted, whatever happened to the one before: stopping at the first that cannot be
        // ended would leave every later holder carrying the old grants, after the change itself has committed.
        List<Result> notEnded = [];
        var endedCount = 0;
        foreach (var holderId in holderIds)
        {
            // A holder that is not a user's Guid is a service identity. It is never issued a locally signed
            // token or a session, so it has nothing to end; the next one is still ended.
            if (!Guid.TryParse(holderId, out var userId))
            {
                AuthorizationEndpointLog<TOwner>.RoleHolderHasNoSession(logger, roleName, holderId);
                continue;
            }

            var ended = await revocations.RevokeAll(userId, revokedAt, ct).ConfigureAwait(false);
            // A result that neither succeeded nor failed (a cancel) passes up whole, never as the failure below (FDW-6830).
            if (ended.IsCancelled)
                return ended;

            if (!ended.IsSuccess)
            {
                notEnded.Add(ended.Caused(AuthorizationEndpointLog<TOwner>.RoleHolderSessionsNotEnded(logger, roleName, holderId)));
                continue;
            }

            endedCount++;
        }

        if (notEnded.Count > 0)
            return notEnded.Count == 1 ? notEnded[0] : Failure.Combine(notEnded);

        AuthorizationEndpointLog<TOwner>.RoleHolderSessionsEnded(logger, roleName, endedCount);
        return Result.Succeeded();
    }
}
