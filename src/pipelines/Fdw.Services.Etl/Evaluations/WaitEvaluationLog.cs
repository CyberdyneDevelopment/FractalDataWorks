using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Evaluations;

/// <summary>
/// MessageLogging for the evaluations on waiting pipeline runs (FDW-3161, FDW-3975): the level of evaluations an owner states, the gate that holds new runs, and the waiting runs
/// reported to the evaluation evaluator.
/// EventId range: 22140-22166 (the leading digit of an id that surfaces as an answer names its category: 2 a refusal, 3 a missing owner, 6 a configuration fault, 9 an internal one, 4 a conflict).
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("WAITEVALUATION")]
public static partial class WaitEvaluationLog<T>
{
    /// <summary>Logs a server that states that it takes the evaluations of a level above it.</summary>
    [MessageLogging(EventId = 22142, Level = LogLevel.Error,
        Message = "The server states its evaluations on waiting runs as '{mode}', but the server has no level above it: it states its own evaluations or states none", ClientMessage = "The server states its evaluations on waiting runs as '{mode}', but the server has no level above it: it states its own evaluations or states none")]
    public static partial IGenericMessage ServerInherits(ILogger<T> logger, string mode);

    /// <summary>Logs a run whose pipeline states nothing about evaluations.</summary>
    [MessageLogging(EventId = 22148, Level = LogLevel.Error,
        Message = "The pipeline '{pipeline}' has no level of evaluations on waiting runs, so whether a run of it is stopped cannot be decided", ClientMessage = "The pipeline '{pipeline}' has no level of evaluations on waiting runs, so whether a run of it is stopped cannot be decided")]
    public static partial IGenericMessage PipelineHasNoLevel(ILogger<T> logger, string pipeline);

    /// <summary>Logs a run whose schedule states nothing about evaluations.</summary>
    [MessageLogging(EventId = 22149, Level = LogLevel.Error,
        Message = "The schedule '{schedule}' has no level of evaluations on waiting runs, so whether a run it starts is stopped cannot be decided", ClientMessage = "The schedule '{schedule}' has no level of evaluations on waiting runs, so whether a run it starts is stopped cannot be decided")]
    public static partial IGenericMessage ScheduleHasNoLevel(ILogger<T> logger, string schedule);

    /// <summary>Logs a run that was not taken because an evaluation stops new runs.</summary>
    [MessageLogging(EventId = 22150, Level = LogLevel.Warning,
        Message = "A run of '{pipeline}' is not taken: the evaluation '{evaluation}' of {owner} on waiting runs stops new runs", ClientMessage = "A run of '{pipeline}' is not taken: the evaluation '{evaluation}' of {owner} on waiting runs stops new runs")]
    public static partial IGenericMessage RunStopped(ILogger<T> logger, string pipeline, string evaluation, string owner);

    /// <summary>Logs a run that is closed as not executed because an evaluation on waiting runs stops new runs, naming the evaluation in the reason.</summary>
    [MessageLogging(EventId = 22151, Level = LogLevel.Warning, Message = "A run of '{pipeline}' is not taken: {reason}", ClientMessage = "A run of '{pipeline}' is not taken")]
    public static partial IGenericMessage RunNotTaken(ILogger<T> logger, string pipeline, string reason);

    /// <summary>Logs a server that states no level of evaluations, or a mode it cannot take.</summary>
    [MessageLogging(EventId = 22152, Level = LogLevel.Error,
        Message = "The server states no level of evaluations on waiting runs, or a mode other than Own and None: its row in pipe.WaitEvaluationLevel is missing or states '{mode}'", ClientMessage = "The server states no level of evaluations on waiting runs, or a mode other than Own and None: its row in pipe.WaitEvaluationLevel is missing or states '{mode}'")]
    public static partial IGenericMessage ServerLevelMissing(ILogger<T> logger, string? mode);

    /// <summary>Logs a level that states a mode that is not an option of WaitEvaluationModes.</summary>
    [MessageLogging(EventId = 22153, Level = LogLevel.Error, Message = "{owner} states the mode '{mode}' of evaluations on waiting runs, which is not one of Inherit, Own and None", ClientMessage = "{owner} states the mode '{mode}' of evaluations on waiting runs, which is not one of Inherit, Own and None")]
    public static partial IGenericMessage ModeUnknown(ILogger<T> logger, string owner, string mode);

    /// <summary>Logs rows of the evaluations that could not be read.</summary>
    [MessageLogging(EventId = 62155, Level = LogLevel.Error, Message = "The {container} of evaluations on waiting runs could not be read: {reason}", ClientMessage = "The {container} of evaluations on waiting runs could not be read")]
    public static partial IGenericMessage RowsNotRead(ILogger<T> logger, string container, string? reason);

    /// <summary>Logs an evaluation whose owner is not a pipeline or a schedule that exists.</summary>
    [MessageLogging(EventId = 22156, Level = LogLevel.Error, Message = "The {what} is owned by {kind} '{owner}', which does not exist", ClientMessage = "The {what} is owned by {kind} '{owner}', which does not exist")]
    public static partial IGenericMessage OwnerUnknown(ILogger<T> logger, string what, string kind, string owner);

    /// <summary>Logs a level that is refused when it is saved, naming the member and why.</summary>
    [MessageLogging(EventId = 22157, Level = LogLevel.Warning, Message = "The level of evaluations on waiting runs is refused at {member}: {reason}",
        ClientMessage = "The level of evaluations on waiting runs is refused at {member}: {reason}")]
    public static partial IGenericMessage Refused(ILogger<T> logger, string member, string reason);

    /// <summary>Logs a level that could not be written.</summary>
    [MessageLogging(EventId = 92158, Level = LogLevel.Error, Message = "The level of evaluations on waiting runs of {owner} could not be written: {reason}", ClientMessage = "The level of evaluations on waiting runs of {owner} could not be written")]
    public static partial IGenericMessage NotWritten(ILogger<T> logger, string owner, string? reason);

    /// <summary>Logs an owner a level is read or written for that does not exist.</summary>
    [MessageLogging(EventId = 32159, Level = LogLevel.Warning, Message = "There is no {kind} '{owner}' to state evaluations on waiting runs",
        ClientMessage = "There is no {kind} '{owner}' to state evaluations on waiting runs")]
    public static partial IGenericMessage NoSuchOwner(ILogger<T> logger, string kind, string owner);

    /// <summary>Logs the level of an owner that is being deleted and could not be removed.</summary>
    [MessageLogging(EventId = 92160, Level = LogLevel.Error, Message = "The level of evaluations on waiting runs of {owner} could not be removed: {reason}", ClientMessage = "The level of evaluations on waiting runs of {owner} could not be removed")]
    public static partial IGenericMessage NotReleased(ILogger<T> logger, string owner, string? reason);

    /// <summary>Logs a waiting run that names no tenant, so the evaluations of its pipeline cannot be judged for it (FDW-3975).</summary>
    [MessageLogging(EventId = 22161, Level = LogLevel.Warning,
        Message = "A waiting run of '{pipeline}' names no tenant, so it is not counted against the evaluations on waiting runs of the pipeline", ClientMessage = "A waiting run of '{pipeline}' names no tenant, so it is not counted against the evaluations on waiting runs of the pipeline")]
    public static partial IGenericMessage WaitingRunHasNoTenant(ILogger<T> logger, string pipeline);

    /// <summary>Logs a count of waiting runs that the evaluator could not judge (FDW-3975).</summary>
    [MessageLogging(EventId = 22162, Level = LogLevel.Warning,
        Message = "The waiting runs of '{pipeline}' were not judged against its evaluations: {reason}", ClientMessage = "The waiting runs of '{pipeline}' were not judged against its evaluations")]
    public static partial IGenericMessage WaitingRunsNotJudged(ILogger<T> logger, string pipeline, string? reason);

    /// <summary>Logs a report of waiting runs that threw (FDW-3975).</summary>
    [MessageLogging(EventId = 92161, Level = LogLevel.Error, Message = "Reporting the waiting runs of '{pipeline}' to the evaluation evaluator failed", ClientMessage = "Reporting the waiting runs of '{pipeline}' to the evaluation evaluator failed")]
    public static partial IGenericMessage WaitingRunsReportFailed(ILogger<T> logger, Exception ex, string pipeline);

    /// <summary>Logs a run that names no tenant, so the evaluations on waiting runs cannot say whether it is held (FDW-3975).</summary>
    [MessageLogging(EventId = 22165, Level = LogLevel.Error,
        Message = "A run of '{pipeline}' names no tenant, so the evaluations on waiting runs cannot say whether it is held; it is not taken", ClientMessage = "A run of '{pipeline}' names no tenant, so the evaluations on waiting runs cannot say whether it is held; it is not taken")]
    public static partial IGenericMessage HoldRunHasNoTenant(ILogger<T> logger, string pipeline);

    /// <summary>Logs a run for which the evaluations of its owner were not read, so it is not taken (FDW-3975).</summary>
    [MessageLogging(EventId = 22167, Level = LogLevel.Error,
        Message = "The evaluations on waiting runs of the {kind} a run of '{pipeline}' is held by were not read, so it is not taken", ClientMessage = "The evaluations on waiting runs of the {kind} a run of '{pipeline}' is held by were not read, so it is not taken")]
    public static partial IGenericMessage HoldEvaluationsNotRead(ILogger<T> logger, string pipeline, string kind);

    /// <summary>Logs a matching rule whose policy did not act, so the run is not taken (FDW-9493): a hold the policy keeps was not opened.</summary>
    [MessageLogging(EventId = 92168, Level = LogLevel.Error,
        Message = "The policy of rule {rule} of the evaluation '{evaluation}' did not act on a run of '{pipeline}', so it is not taken: {reason}", ClientMessage = "The policy of rule {rule} of the evaluation '{evaluation}' did not act on a run of '{pipeline}', so it is not taken")]
    public static partial IGenericMessage HoldPolicyNotActed(ILogger<T> logger, string pipeline, string evaluation, int rule, string? reason);

    /// <summary>Logs the open holds of the subject a run belongs to that were not read, so it is not taken (FDW-9493).</summary>
    [MessageLogging(EventId = 92169, Level = LogLevel.Error,
        Message = "The open holds of the {kind} a run of '{pipeline}' belongs to were not read, so it is not taken: {reason}", ClientMessage = "The open holds of the {kind} a run of '{pipeline}' belongs to were not read, so it is not taken")]
    public static partial IGenericMessage HoldsNotRead(ILogger<T> logger, string pipeline, string kind, string? reason);

    /// <summary>Logs a run held by a hold a policy keeps open (FDW-9493), though no rule holds now.</summary>
    [MessageLogging(EventId = 22168, Level = LogLevel.Warning,
        Message = "A run of '{pipeline}' is held: the evaluation '{evaluation}' opened a hold on the {kind} that is still open", ClientMessage = "A run of '{pipeline}' is held: the evaluation '{evaluation}' opened a hold on the {kind} that is still open")]
    public static partial IGenericMessage RunHeldByOpenHold(ILogger<T> logger, string pipeline, string evaluation, string kind);

    /// <summary>Logs a waiting run that names a schedule but not its Id, so it is not counted against the evaluations of the schedule (FDW-3975).</summary>
    [MessageLogging(EventId = 32163, Level = LogLevel.Warning,
        Message = "A waiting run of '{pipeline}' names the schedule '{schedule}' but not its Id, so it is not counted against the evaluations of that schedule", ClientMessage = "A waiting run of '{pipeline}' names the schedule '{schedule}' but not its Id, so it is not counted against the evaluations of that schedule")]
    public static partial IGenericMessage WaitingRunHasNoScheduleId(ILogger<T> logger, string pipeline, string schedule);

    /// <summary>Logs a run started by a schedule that carries no schedule Id, so the evaluations of that schedule cannot say whether it is held (FDW-3975).</summary>
    [MessageLogging(EventId = 32166, Level = LogLevel.Error,
        Message = "A run of '{pipeline}' names the schedule '{schedule}' but not its Id, so the evaluations of that schedule cannot say whether it is held; it is not taken", ClientMessage = "A run of '{pipeline}' names the schedule '{schedule}' but not its Id, so the evaluations of that schedule cannot say whether it is held; it is not taken")]
    public static partial IGenericMessage HoldScheduleIdMissing(ILogger<T> logger, string pipeline, string schedule);

    /// <summary>Logs a run whose level is owned by a kind that is not one of the kinds a level can have, so no subject can be built to judge it (FDW-9495).</summary>
    [MessageLogging(EventId = 22169, Level = LogLevel.Error,
        Message = "A run of '{pipeline}' is held by the level of '{owner}', whose kind is not one of the kinds a level can have; it is not taken", ClientMessage = "A run of '{pipeline}' is held by the level of '{owner}', whose kind is not one of the kinds a level can have; it is not taken")]
    public static partial IGenericMessage HoldOwnerKindUnknown(ILogger<T> logger, string pipeline, string owner);

    /// <summary>Logs a host that runs graph pipelines but registered no evaluations of the run queue, so a run that waits could not be judged (FDW-9495).</summary>
    [MessageLogging(EventId = 22170, Level = LogLevel.Critical,
        Message = "The host runs graph pipelines but registered no IEvaluations<RunQueue>, so the runs that wait could not be judged against Waits evaluations; the host does not start", ClientMessage = "The host runs graph pipelines but registered no IEvaluations<RunQueue>, so the runs that wait could not be judged against Waits evaluations; the host does not start")]
    public static partial IGenericMessage RunQueueEvaluationsNotRegistered(ILogger<T> logger);

    /// <summary>Error: a wait evaluation level needs its owner kind; an empty kind is refused.</summary>
    [MessageLogging(EventId = 21800, Level = LogLevel.Error,
        Message = "A wait evaluation level needs the kind of its owner (server, pipeline or schedule), and the kind given is empty", ClientMessage = "A wait evaluation level needs the kind of its owner (server, pipeline or schedule), and the kind given is empty")]
    public static partial IGenericMessage OwnerKindRequired(ILogger<T> logger);

    /// <summary>Error: releasing an owner's level needs the owner's name; an empty name is refused.</summary>
    [MessageLogging(EventId = 21801, Level = LogLevel.Error,
        Message = "Releasing the wait evaluation level of a {ownerKind} needs its name, and the name given is empty", ClientMessage = "Releasing the wait evaluation level of a {ownerKind} needs its name, and the name given is empty")]
    public static partial IGenericMessage OwnerNameRequired(ILogger<T> logger, string ownerKind);
}
