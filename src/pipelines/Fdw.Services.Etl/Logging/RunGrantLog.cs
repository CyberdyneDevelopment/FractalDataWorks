using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Logging;

/// <summary>
/// MessageLogging for the stored grants of runs (FDW-6144): the refusals of the grant service. Every refusal is logged and returned in the failure result, numbered in the category of what it says: a
/// request that is not valid (2), a grant that does not exist (3) and a configuration row that cannot be read or written (7). EventId range: 21293, 21294, 21295, 31296, 71297 to 71301.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("RUNGRANT")]
public static partial class RunGrantLog<T>
{
    /// <summary>Logs a grant asked for by a caller that is no person.</summary>
    [MessageLogging(EventId = 21293, Level = LogLevel.Error,
        Message = "A run grant was asked for by a caller that is no person, so there is nobody for the runs to act as",
        ClientMessage = "Only a signed-in person can give a grant")]
    public static partial IGenericMessage PersonMissing(ILogger<T> logger);

    /// <summary>Logs a grant whose end is not in the future.</summary>
    [MessageLogging(EventId = 21294, Level = LogLevel.Error,
        Message = "A run grant for person {personId} was asked to end at {expiresAt}, which is not after {now}",
        ClientMessage = "A grant must end later than now")]
    public static partial IGenericMessage ExpiryNotFuture(ILogger<T> logger, Guid personId, DateTimeOffset expiresAt, DateTimeOffset now);

    /// <summary>Logs a grant that allows nothing.</summary>
    [MessageLogging(EventId = 21295, Level = LogLevel.Error,
        Message = "A run grant for person {personId} states no permission, so it would allow nothing",
        ClientMessage = "A grant must state at least one permission")]
    public static partial IGenericMessage PermissionsMissing(ILogger<T> logger, Guid personId);

    /// <summary>Logs a grant asked for, or revoked, that does not exist in the caller's tenant.</summary>
    [MessageLogging(EventId = 31296, Level = LogLevel.Error,
        Message = "Run grant {grantId} is not a grant of the caller's tenant",
        ClientMessage = "That grant does not exist")]
    public static partial IGenericMessage NotFound(ILogger<T> logger, Guid grantId);

    /// <summary>Logs a grant that could not be read.</summary>
    [MessageLogging(EventId = 71297, Level = LogLevel.Error,
        Message = "Run grant {grantId} could not be read: {reason}", ClientMessage = "Run grant {grantId} could not be read")]
    public static partial IGenericMessage NotRead(ILogger<T> logger, Guid grantId, string? reason);

    /// <summary>Logs a grant that could not be written or revoked.</summary>
    [MessageLogging(EventId = 71298, Level = LogLevel.Error,
        Message = "Run grant {grantId} could not be written or revoked: {reason}", ClientMessage = "Run grant {grantId} could not be written or revoked")]
    public static partial IGenericMessage NotWritten(ILogger<T> logger, Guid grantId, string? reason);

    /// <summary>Logs a pass of the clean-up: how many grants it removed.</summary>
    [MessageLogging(EventId = 71299, Level = LogLevel.Information,
        Message = "The clean-up of run grants removed {removed} of the {ended} grants that are past the time they are kept; the rest are still named by a schedule or an answer request")]
    public static partial IGenericMessage EndedRemoved(ILogger<T> logger, int removed, int ended);

    /// <summary>Logs a pass of the clean-up that removed nothing because the time a grant is kept is not set.</summary>
    [MessageLogging(EventId = 71300, Level = LogLevel.Debug,
        Message = "Setting '{setting}' is not set to a positive number, so no ended run grant is removed")]
    public static partial IGenericMessage RetentionNotSet(ILogger<T> logger, string setting);

    /// <summary>Logs a pass of the clean-up that stopped.</summary>
    [MessageLogging(EventId = 71301, Level = LogLevel.Error,
        Message = "The clean-up of run grants stopped: {what}: {reason}. The next pass tries again", ClientMessage = "The clean-up of run grants stopped: {what}. The next pass tries again")]
    public static partial IGenericMessage CleanupFailed(ILogger<T> logger, string what, string? reason);
}
