using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Results;
using Fdw.Services.TokenManagers.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Users.Endpoints;

// What follows a stored change that takes a user's access away (FDW-8406).
internal static class UserSignIns
{
    private const string UserItemKind = "User";

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result> End<TOwner>(
        ITokenRevocationStore revocations, Guid userId, string idOrName, ILogger<TOwner> logger, CancellationToken cancellationToken)
    {
        var ended = await revocations.RevokeAll(userId, DateTimeOffset.UtcNow, cancellationToken).ConfigureAwait(false);
        return ended.IsSuccess
            ? ended
            : ended.Caused(UserEndpointLog<TOwner>.UserSignInsNotEnded(logger, idOrName, ended.CurrentMessage));
    }

    // Recorded whether or not the sign-ins were ended: the change is stored either way. A host that registers no audit still makes the
    // change, and the log says it was not recorded.
    [RunsToCompletion("The change to the user is committed; a stop would leave it without its audit record.")]
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result> Record<TOwner>(
        IAdministrativeAudit? audit, Result ended, string changeType, Guid userId, string idOrName, string? before, string? after,
        ILogger<TOwner> logger)
    {
        if (audit is null)
        {
            UserEndpointLog<TOwner>.UserChangeNotRecordedNoAudit(logger, changeType, idOrName);
            return ended;
        }

        var recorded = await audit.RecordCommitted(
            new AdministrativeChangeEntry(
                changeType, UserItemKind, userId.ToString(), AdministrativeLevels.ByName("Platform"), null, before, after, null)).ConfigureAwait(false);
        if (recorded.IsSuccess)
            return ended;

        return ended.IsSuccess
            ? recorded.Caused(UserEndpointLog<TOwner>.UserSignInChangeNotAudited(logger, idOrName, recorded.CurrentMessage))
            : Failure.Combine([ended, recorded]);
    }
}
