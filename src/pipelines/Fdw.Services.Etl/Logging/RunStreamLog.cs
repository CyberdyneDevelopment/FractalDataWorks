using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Logging;

/// <summary>
/// MessageLogging for the pieces a run gives its person (FDW-6140). A reader who is not the person and not in the audience is refused (4); a store that is not named or a setting that is not set is a host that is
/// wrong (6); a piece that cannot be written or read is a dependency that failed (7). EventId range: 40850 to 40852, 60854, 60855, 60857, 70853, 70854, 70856 and 70858 (warnings), 70857, 70859 to 70861.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("PIPERUNSTREAM")]
public static partial class RunStreamLog<T>
{
    /// <summary>Logs a read of the pieces of a run by a person they are not addressed to.</summary>
    [MessageLogging(EventId = 40850, Level = LogLevel.Error,
        Message = "Person {person} asked for the pieces of run chain {claimRootId}, which are addressed to another person, and the host's audience does not name them",
        ClientMessage = "That run's pieces are not yours")]
    public static partial IGenericMessage NotYours(ILogger<T> logger, Guid person, Guid claimRootId);

    /// <summary>Logs a read of the pieces of a run by a caller that is no person.</summary>
    [MessageLogging(EventId = 40851, Level = LogLevel.Error,
        Message = "The pieces of a run are read for a person, and the caller is not one",
        ClientMessage = "Only a person follows a run")]
    public static partial IGenericMessage CallerIsNoPerson(ILogger<T> logger);

    /// <summary>Logs a read of the pieces of a run by a caller with no tenant.</summary>
    [MessageLogging(EventId = 40852, Level = LogLevel.Error,
        Message = "The pieces of a run are read in a tenant, and the caller has none",
        ClientMessage = "A run is followed in a tenant, and the caller has none")]
    public static partial IGenericMessage CallerHasNoTenant(ILogger<T> logger);

    /// <summary>Logs a host that names no operational store.</summary>
    [MessageLogging(EventId = 60854, Level = LogLevel.Error,
        Message = "The pieces of a run cannot be kept: no operational store is named",
        ClientMessage = "The host cannot keep the pieces of a run")]
    public static partial IGenericMessage NoStore(ILogger<T> logger);

    /// <summary>Logs a stream setting that is not set to a positive number.</summary>
    [MessageLogging(EventId = 60855, Level = LogLevel.Error,
        Message = "The setting {setting} is not set to a positive number, so the pieces of a run are not {action}",
        ClientMessage = "The host's stream settings are not set")]
    public static partial IGenericMessage SettingNotSet(ILogger<T> logger, string setting, string action);

    /// <summary>Logs a piece that could not be written.</summary>
    [MessageLogging(EventId = 70853, Level = LogLevel.Error,
        Message = "A piece of kind {kind} of run {executionId} could not be written: {reason}",
        ClientMessage = "A piece of the run could not be written")]
    public static partial IGenericMessage NotWritten(ILogger<T> logger, string kind, Guid executionId, string? reason);

    /// <summary>Logs a piece that was kept and could not be pushed: the person gets it by asking the stream from the last sequence they hold.</summary>
    [MessageLogging(EventId = 70856, Level = LogLevel.Warning,
        Message = "The piece {pieceId} of run {executionId} was kept and was not pushed to the person: {reason}",
        ClientMessage = "A piece of the run was kept and not pushed")]
    public static partial IGenericMessage NotPushed(ILogger<T> logger, Guid pieceId, Guid executionId, string? reason);

    /// <summary>Logs a run that ended while its pieces still waited to be written.</summary>
    [MessageLogging(EventId = 70857, Level = LogLevel.Error,
        Message = "The pieces the run made were not all written within {seconds} seconds",
        ClientMessage = "The pieces of the run could not be written in time")]
    public static partial IGenericMessage NotSettled(ILogger<T> logger, double seconds);

    /// <summary>Logs a piece that could not be written and what the host answered.</summary>
    [MessageLogging(EventId = 70858, Level = LogLevel.Warning,
        Message = "A piece of kind {kind} of run {executionId} could not be written at attempt {attempt}, and the host answered {answer}",
        ClientMessage = "A piece of the run could not be written")]
    public static partial IGenericMessage FailureAnswered(ILogger<T> logger, string kind, Guid executionId, int attempt, string answer);

    /// <summary>Logs a run the host stops because a piece could not be written.</summary>
    [MessageLogging(EventId = 70859, Level = LogLevel.Error,
        Message = "A piece of kind {kind} of run {executionId} could not be written, and the host stops the run",
        ClientMessage = "The run was stopped because a piece of it could not be written")]
    public static partial IGenericMessage FailureStopsRun(ILogger<T> logger, string kind, Guid executionId);

    /// <summary>Logs a run that stops because the host gave no answer for a piece that could not be written.</summary>
    [MessageLogging(EventId = 70860, Level = LogLevel.Error,
        Message = "A piece of kind {kind} of run {executionId} could not be written, and the host gave no answer, so the run stops: {reason}",
        ClientMessage = "The run was stopped because a piece of it could not be written")]
    public static partial IGenericMessage FailureNotAnswered(ILogger<T> logger, string kind, Guid executionId, string? reason);

    /// <summary>Logs a write of a piece that threw, which stops the run.</summary>
    [MessageLogging(EventId = 70861, Level = LogLevel.Error,
        Message = "The write of a piece of kind {kind} of run {executionId} threw, so the run stops",
        ClientMessage = "The run was stopped because a piece of it could not be written")]
    public static partial IGenericMessage WriteThrew(ILogger<T> logger, Exception exception, string kind, Guid executionId);

    /// <summary>Logs an audience that could not say who follows a run, so a piece went to nobody because of it.</summary>
    [MessageLogging(EventId = 70862, Level = LogLevel.Warning,
        Message = "Who else follows run chain {claimRootId} could not be read, so a piece of it is sent to nobody that audience would have named: {reason}", ClientMessage = "Who else follows run chain {claimRootId} could not be read, so a piece of it is sent to nobody that audience would have named")]
    public static partial IGenericMessage AudienceNotRead(ILogger<T> logger, Guid claimRootId, string? reason);

    /// <summary>Logs the pieces of a run chain that could not be read.</summary>
    [MessageLogging(EventId = 70854, Level = LogLevel.Error,
        Message = "The pieces of run chain {claimRootId} could not be read: {reason}",
        ClientMessage = "The pieces of the run could not be read")]
    public static partial IGenericMessage NotRead(ILogger<T> logger, Guid claimRootId, string? reason);

    /// <summary>Logs a restarted run whose chain cannot be followed back to its first run (FDW-8038).</summary>
    [MessageLogging(EventId = 60857, Level = LogLevel.Error,
        Message = "The restarts of run {executionId} cannot be followed back to the first run: {reason}",
        ClientMessage = "The pieces of the run could not be read")]
    public static partial IGenericMessage ChainNotFollowed(ILogger<T> logger, Guid executionId, string reason);

    /// <summary>Logs an audience that could not say whether a person may follow a run.</summary>
    [MessageLogging(EventId = 70863, Level = LogLevel.Error,
        Message = "An audience of run chain {claimRootId} could not say whether the person may follow it, which is not a yes: {reason}",
        ClientMessage = "The pieces of the run could not be read")]
    public static partial IGenericMessage AudienceNotAsked(ILogger<T> logger, Guid claimRootId, string reason);
}
