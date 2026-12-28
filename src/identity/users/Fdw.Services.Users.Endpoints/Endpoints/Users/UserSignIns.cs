using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Results;
using Fdw.Services.TokenManagers.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Users.Endpoints;

// What follows a stored change that takes a user's access away (FDW-8406).
internal static class UserSignIns
{
    private const string UserItemKind = "User";

    internal static async Task<IGenericResult> End(
        ITokenRevocationStore revocations, Guid userId, string idOrName, ILogger logger, CancellationToken cancellationToken)
    {
        var ended = await revocations.RevokeAll(userId, DateTimeOffset.UtcNow, cancellationToken).ConfigureAwait(false);
        return ended.IsFailure
            ? GenericResult.Caused(ended, UserEndpointLog.UserSignInsNotEnded(logger, idOrName, ended.CurrentMessage))
            : GenericResult.Success();
    }

    // Recorded whether or not the sign-ins were ended: the change is stored either way. A host that registers no audit still makes the
    // change, and the log says it was not recorded.
    internal static async Task<IGenericResult> Record(
        IAdministrativeAudit? audit, IGenericResult ended, string changeType, Guid userId, string idOrName, string? before, string? after,
        ILogger logger, CancellationToken cancellationToken)
    {
        if (audit is null)
        {
            UserEndpointLog.UserChangeNotRecordedNoAudit(logger, changeType, idOrName);
            return ended;
        }

        var recorded = await audit.Record(
            new AdministrativeChangeEntry(
                changeType, UserItemKind, userId.ToString(), AdministrativeLevels.ByName("Platform"), null, before, after, null),
            cancellationToken).ConfigureAwait(false);
        if (ended.IsFailure)
            return ended;

        return recorded.IsFailure
            ? GenericResult.Caused(recorded, UserEndpointLog.UserSignInChangeNotAudited(logger, idOrName, recorded.CurrentMessage))
            : GenericResult.Success();
    }
}
