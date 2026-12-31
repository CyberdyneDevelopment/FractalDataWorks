using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// MessageLogging for keeping the requests of accepted pipeline runs and taking them up again after a restart (FDW-3216).
/// EventId range: 21800–21802, 22117, 22121, 22124, 22126, 22128, 22132, 22134, 22136, 22714–22715, 22717, 22721–22730, 22737–22740, 22742–22747, 22748–22750, 22752–22754, 22757–22758, 22764–22765, 62127, 62133, 62711, 72116, 72118, 72123, 72129, 72716, 72756; log lines 11006–11015 (band 1).
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("PIPELINERUN")]
public static partial class PipelineRunRecoveryLog<T>
{
    /// <summary>Logs a request that could not be written, so the run is not accepted.</summary>
    [MessageLogging(EventId = 72116, Level = LogLevel.Error,
        Message = "The request of pipeline run {executionId} could not be written, so the run cannot be taken up again after a restart and is not accepted: {reason}", ClientMessage = "The request of pipeline run {executionId} could not be written, so the run cannot be taken up again after a restart and is not accepted")]
    public static partial IGenericMessage RequestNotWritten(ILogger<T> logger, Guid executionId, string? reason);

    /// <summary>Logs a run parameter whose value cannot be kept with the request.</summary>
    [MessageLogging(EventId = 22117, Level = LogLevel.Error,
        Message = "Run parameter '{parameter}' holds a value of type {type}, which the record of a run's request cannot keep: {reason}", ClientMessage = "Run parameter '{parameter}' holds a value of type {type}, which the record of a run's request cannot keep")]
    public static partial IGenericMessage ValueNotKept(ILogger<T> logger, string parameter, string type, string reason);

    /// <summary>Logs a recorded request that cannot be read.</summary>
    [MessageLogging(EventId = 72118, Level = LogLevel.Error,
        Message = "The recorded request of pipeline run {executionId} cannot be read: {reason}", ClientMessage = "The recorded request of pipeline run {executionId} cannot be read")]
    public static partial IGenericMessage RequestUnreadable(ILogger<T> logger, Guid executionId, string reason);

    /// <summary>Logs the runs a host takes up again as it starts.</summary>
    [MessageLogging(EventId = 11006, Level = LogLevel.Information,
        Message = "The host takes up {recovered} pipeline runs that were accepted and not started, {held} of them held, and {approvals} runs that were waiting for approval; {withoutRequest} unstarted records have no request that can be taken up")]
    public static partial IGenericMessage RunsRecovered(ILogger<T> logger, int recovered, int held, int approvals, int withoutRequest);

    /// <summary>Logs one run taken up again.</summary>
    [MessageLogging(EventId = 11007, Level = LogLevel.Information,
        Message = "Pipeline run {executionId} of '{pipeline}' is taken up again after a restart, {state}")]
    public static partial IGenericMessage RunTakenUp(ILogger<T> logger, Guid executionId, string pipeline, string state);

    /// <summary>Logs that the runs to take up could not be read, so the host does not start (FDW-8827).</summary>
    [MessageLogging(EventId = 22121, Level = LogLevel.Error,
        Message = "The pipeline runs that were accepted and not started could not be read, so the host does not start: {reason}", ClientMessage = "The pipeline runs that were accepted and not started could not be read, so the host does not start")]
    public static partial IGenericMessage RecoveryFailed(ILogger<T> logger, string? reason);

    /// <summary>Logs a stored request whose run is no longer unstarted, removed so it is never started.</summary>
    [MessageLogging(EventId = 11008, Level = LogLevel.Information,
        Message = "The stored request of pipeline run {executionId} is removed: the run is {state}, not unstarted")]
    public static partial IGenericMessage StaleRequestRemoved(ILogger<T> logger, Guid executionId, string state);

    /// <summary>Logs the records under a stopped or lost run that were closed, with the state they were closed in (FDW-3787).</summary>
    [MessageLogging(EventId = 11009, Level = LogLevel.Information,
        Message = "Closed {closedCount} open record(s) of pipeline run {executionId} and the run itself as {state}")]
    public static partial IGenericMessage OpenRecordsClosed(ILogger<T> logger, Guid executionId, int closedCount, string state);

    /// <summary>Logs that the stop-grace setting is missing or not positive, so the host does not start (FDW-3786).</summary>
    [MessageLogging(EventId = 62711, Level = LogLevel.Error,
        Message = "The setting {settingName} is not set to a positive number of seconds, so the host cannot say how long it lets running pipelines finish when it stops; the host does not start", ClientMessage = "The setting {settingName} is not set to a positive number of seconds, so the host cannot say how long it lets running pipelines finish when it stops; the host does not start")]
    public static partial IGenericMessage StopGraceSettingMissing(ILogger<T> logger, string settingName);

    /// <summary>Logs the start of a stop: how many runs are in flight and how long they are given (FDW-3786).</summary>
    [MessageLogging(EventId = 11010, Level = LogLevel.Information,
        Message = "The host is stopping: no new runs are taken, and {runningCount} run(s) in flight have {graceSeconds} second(s) to finish")]
    public static partial IGenericMessage StopDrainStarted(ILogger<T> logger, int runningCount, double graceSeconds);

    /// <summary>Logs the end of a stop: how many runs finished in the time and how many were stopped and marked Interrupted (FDW-3786).</summary>
    [MessageLogging(EventId = 11011, Level = LogLevel.Information,
        Message = "The host stopped its pipeline runs: {finishedCount} finished in the time given, {stoppedCount} were stopped and marked Interrupted")]
    public static partial IGenericMessage StopDrainFinished(ILogger<T> logger, int finishedCount, int stoppedCount);

    /// <summary>Logs a run marked Interrupted because the host stopped it after the time it was given (FDW-3786).</summary>
    [MessageLogging(EventId = 22714, Level = LogLevel.Warning,
        Message = "Pipeline run {executionId} of '{pipeline}' was stopped with the host and marked Interrupted; its request is kept so the next start applies the setting {settingName}", ClientMessage = "Pipeline run {executionId} of '{pipeline}' was stopped with the host and marked Interrupted; its request is kept so the next start applies the setting {settingName}")]
    public static partial IGenericMessage RunInterruptedByStop(ILogger<T> logger, Guid executionId, string pipeline, string settingName);

    /// <summary>Logs a cancelled run whose records could not be read, so it is closed with the reason alone and no figures (FDW-3784).</summary>
    [MessageLogging(EventId = 22715, Level = LogLevel.Warning,
        Message = "Pipeline run {executionId} was cancelled and its records could not be read, so it is closed without the rows it moved: {reason}", ClientMessage = "Pipeline run {executionId} was cancelled and its records could not be read, so it is closed without the rows it moved")]
    public static partial IGenericMessage CancelledRunNotRead(ILogger<T> logger, Guid executionId, string? reason);

    /// <summary>Logs a failed run whose failure kind could not be recorded on it (FDW-3862).</summary>
    [MessageLogging(EventId = 22717, Level = LogLevel.Warning,
        Message = "The kind of failure that ended pipeline run {executionId} could not be recorded on it: {reason}", ClientMessage = "The kind of failure that ended pipeline run {executionId} could not be recorded on it")]
    public static partial IGenericMessage FailureKindNotRecorded(ILogger<T> logger, Guid executionId, string? reason);

    /// <summary>Logs a cut-off run whose destinations' committed rows could not be read, so it cannot be known whether starting it again would load rows twice (FDW-3840).</summary>
    [MessageLogging(EventId = 72716, Level = LogLevel.Error,
        Message = "The rows the destinations of pipeline run {executionId} had committed could not be read: {reason}", ClientMessage = "The rows the destinations of pipeline run {executionId} had committed could not be read")]
    public static partial IGenericMessage CommittedLoadsNotRead(ILogger<T> logger, Guid executionId, string? reason);

    /// <summary>Logs a record of a run that cannot be taken up and could not be closed.</summary>
    [MessageLogging(EventId = 72123, Level = LogLevel.Error,
        Message = "Pipeline run {executionId} cannot be taken up again and its record could not be closed: {reason}", ClientMessage = "Pipeline run {executionId} cannot be taken up again and its record could not be closed")]
    public static partial IGenericMessage RecordNotClosed(ILogger<T> logger, Guid executionId, string? reason);

    /// <summary>Logs a hold that could not be recorded, so a restart will not keep the run's time.</summary>
    [MessageLogging(EventId = 22124, Level = LogLevel.Error,
        Message = "The hold of pipeline run {executionId} until {heldUntil} could not be recorded, so a restart will not keep its time: {reason}", ClientMessage = "The hold of pipeline run {executionId} until {heldUntil} could not be recorded, so a restart will not keep its time")]
    public static partial IGenericMessage HoldNotRecorded(ILogger<T> logger, Guid executionId, DateTimeOffset heldUntil, string? reason);

    /// <summary>Logs a run that was waiting for approval put back where it waits.</summary>
    [MessageLogging(EventId = 11012, Level = LogLevel.Information,
        Message = "Pipeline run {executionId} of '{pipeline}' that was waiting for approval waits for it again after a restart")]
    public static partial IGenericMessage ApprovalWaitsAgain(ILogger<T> logger, Guid executionId, string pipeline);

    /// <summary>Logs a run with no tenant, whose request cannot be kept.</summary>
    [MessageLogging(EventId = 22126, Level = LogLevel.Error,
        Message = "Pipeline run {executionId} of '{pipeline}' has no tenant, so its request cannot be kept and the run is not accepted", ClientMessage = "Pipeline run {executionId} of '{pipeline}' has no tenant, so its request cannot be kept and the run is not accepted")]
    public static partial IGenericMessage RunHasNoTenant(ILogger<T> logger, Guid executionId, string pipeline);

    /// <summary>Logs that the host does not name the operational store the requests are kept in.</summary>
    [MessageLogging(EventId = 62127, Level = LogLevel.Error,
        Message = "The host does not name its operational store, so the requests of pipeline runs cannot be kept or read", ClientMessage = "The host does not name its operational store, so the requests of pipeline runs cannot be kept or read")]
    public static partial IGenericMessage StoreNotNamed(ILogger<T> logger);

    /// <summary>Logs the record of a stored request that cannot be read, left as it is.</summary>
    [MessageLogging(EventId = 22128, Level = LogLevel.Error,
        Message = "The execution record of pipeline run {executionId}, whose request is stored, cannot be read, so the run is not taken up and its request is kept: {reason}", ClientMessage = "The execution record of pipeline run {executionId}, whose request is stored, cannot be read, so the run is not taken up and its request is kept")]
    public static partial IGenericMessage RunRecordUnreadable(ILogger<T> logger, Guid executionId, string? reason);

    /// <summary>Logs a run the host's stop cut off (FDW-3236); what becomes of it depends on its run mode (FDW-7403).</summary>
    [MessageLogging(EventId = 11013, Level = LogLevel.Information,
        Message = "Pipeline run {executionId} of '{pipeline}' was still running when the host stopped: a run carried out at once ends as its pipeline's half-done rule says, a queued run keeps its stored request and the next start decides")]
    public static partial IGenericMessage RunStoppedWithHost(ILogger<T> logger, Guid executionId, string pipeline);

    /// <summary>Logs how many runs carried out at once the host's stop found in flight, and whether every one ended in the time the host gave (FDW-7403).</summary>
    [MessageLogging(EventId = 22723, Level = LogLevel.Information,
        Message = "The host stopped its runs carried out at once: {runs} in flight when it began to stop, every run's task ended in the time the host gave: {allEnded}. How each run ended is in its own lines: 60880 ended, 60881 to 60884 left open")]
    public static partial IGenericMessage AtOnceDrainFinished(ILogger<T> logger, int runs, bool allEnded);

    /// <summary>Logs a metrics row of a cut-off or restarted run that could not be written.</summary>
    [MessageLogging(EventId = 22136, Level = LogLevel.Warning,
        Message = "The metrics row of pipeline run {executionId} could not be written: {reason}", ClientMessage = "The metrics row of pipeline run {executionId} could not be written")]
    public static partial IGenericMessage MetricsNotWritten(ILogger<T> logger, Guid executionId, string? reason);

    /// <summary>Logs the runs found running when the host starts.</summary>
    [MessageLogging(EventId = 11014, Level = LogLevel.Information,
        Message = "{runs} pipeline runs were running when the host stopped")]
    public static partial IGenericMessage RunsWereRunning(ILogger<T> logger, int runs);

    /// <summary>Logs a run that was running when the host stopped, closed and started again as a new run.</summary>
    [MessageLogging(EventId = 11015, Level = LogLevel.Information,
        Message = "Pipeline run {executionId} of '{pipeline}' was running when the host stopped; it is closed as Interrupted and started again as run {newExecutionId}, restart {restart} of {limit}")]
    public static partial IGenericMessage RunStartedAgain(ILogger<T> logger, Guid executionId, string pipeline, Guid newExecutionId, int restart, int limit);

    /// <summary>Logs a run that was running when the host stopped and is not started again.</summary>
    [MessageLogging(EventId = 22132, Level = LogLevel.Warning,
        Message = "Pipeline run {executionId} of '{pipeline}' was running when the host stopped and is not started again: {reason}", ClientMessage = "Pipeline run {executionId} of '{pipeline}' was running when the host stopped and is not started again")]
    public static partial IGenericMessage RunNotStartedAgain(ILogger<T> logger, Guid executionId, string pipeline, string reason);

    /// <summary>Logs the setting that limits how often a cut-off run is started again when it is not set.</summary>
    [MessageLogging(EventId = 62133, Level = LogLevel.Error,
        Message = "The setting '{setting}' that limits how many times the host starts a cut-off pipeline run again is not set or is negative, so no cut-off run is started again", ClientMessage = "The setting '{setting}' that limits how many times the host starts a cut-off pipeline run again is not set or is negative, so no cut-off run is started again")]
    public static partial IGenericMessage RestartLimitMissing(ILogger<T> logger, string setting);

    /// <summary>Logs that the setting that limits how often a cut-off run is started again could not be read (FDW-10818).</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="setting">The setting.</param>
    /// <param name="runs">The number of cut-off runs.</param>
    /// <param name="reason">The failure of the read.</param>
    [MessageLogging(EventId = 72759, Level = LogLevel.Error,
        Message = "The setting '{setting}' could not be read, so the {runs} pipeline runs that were cut off are left as they are and looked at again at the next pass: {reason}", ClientMessage = "The setting '{setting}' could not be read, so the {runs} pipeline runs that were cut off are left as they are and looked at again at the next pass")]
    public static partial IGenericMessage RestartLimitNotRead(ILogger<T> logger, string setting, int runs, string? reason);

    /// <summary>Logs that the cut-off runs are left for the next pass (FDW-10818).</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="runs">The number of cut-off runs.</param>
    /// <param name="reason">The reason.</param>
    [MessageLogging(EventId = 72764, Level = LogLevel.Information,
        Message = "The {runs} pipeline runs that were cut off stay stored for the next pass: {reason}")]
    public static partial IGenericMessage CutOffRunsStay(ILogger<T> logger, int runs, string? reason);

    /// <summary>Logs a cut-off run that could not be started again.</summary>
    [MessageLogging(EventId = 22134, Level = LogLevel.Error,
        Message = "Pipeline run {executionId} was running when the host stopped and could not be started again: {reason}", ClientMessage = "Pipeline run {executionId} was running when the host stopped and could not be started again")]
    public static partial IGenericMessage StartAgainFailed(ILogger<T> logger, Guid executionId, string? reason);

    /// <summary>Logs a cut-off run that has no stored request left.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="executionId">The run.</param>
    [MessageLogging(EventId = 22749, Level = LogLevel.Warning,
        Message = "Pipeline run {executionId} has no stored request left, because another start has replaced or ended it; nothing is written", ClientMessage = "Pipeline run {executionId} has no stored request left, because another start has replaced or ended it; nothing is written")]
    public static partial IGenericMessage RunAlreadyReplaced(ILogger<T> logger, Guid executionId);

    /// <summary>Logs that this host's Host row could not be read, so the host cannot say whose runs are its own (FDW-4084).</summary>
    [MessageLogging(EventId = 22721, Level = LogLevel.Error,
        Message = "The Host row named '{hostName}' could not be used, so this host has no identity to stamp a run's request with or to find its own runs by; no run is accepted or taken up: {reason}", ClientMessage = "The Host row named '{hostName}' could not be used, so this host has no identity to stamp a run's request with or to find its own runs by; no run is accepted or taken up")]
    public static partial IGenericMessage HostRowUnavailable(ILogger<T> logger, string hostName, string? reason);

    /// <summary>Logs that the run executor, starting on a standby copy, takes up no stored run (FDW-8432). Information, so a standby proof can read it in the journal.</summary>
    /// <param name="logger">The logger.</param>
    [MessageLogging(EventId = 22726, Level = LogLevel.Information,
        Message = "This copy is standby as the run executor starts, so it takes up no stored run: it reads none, starts none again and closes none; the stored runs stay for the copy that accepted them")]
    public static partial IGenericMessage StandbyTakesUpNoStoredRun(ILogger<T> logger);

    /// <summary>Logs that the run executor takes up no stored run because this copy's role cannot be read (FDW-8432).</summary>
    /// <param name="logger">The logger.</param>
    [MessageLogging(EventId = 22727, Level = LogLevel.Warning,
        Message = "The role of this copy could not be read as the run executor starts, so it takes up no stored run; the slot role's own error says why", ClientMessage = "The role of this copy could not be read as the run executor starts, so it takes up no stored run; the slot role's own error says why")]
    public static partial IGenericMessage RoleUnknownTakesUpNoStoredRun(ILogger<T> logger);

    /// <summary>Logs a stored run that another slot's copy accepted, which this copy leaves as it is (FDW-8432).</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="executionId">The run.</param>
    /// <param name="acceptedSlot">The slot whose copy accepted it.</param>
    /// <param name="slot">This copy's slot.</param>
    [MessageLogging(EventId = 22724, Level = LogLevel.Warning,
        Message = "The stored run {executionId} was accepted by the copy on slot '{acceptedSlot}', so this copy on slot '{slot}' leaves it as it is: it does not start it again or close it; the copy that accepted it takes it up", ClientMessage = "The stored run {executionId} was accepted by the copy on slot '{acceptedSlot}', so this copy on slot '{slot}' leaves it as it is: it does not start it again or close it; the copy that accepted it takes it up")]
    public static partial IGenericMessage RunOfAnotherSlotLeft(ILogger<T> logger, Guid executionId, string acceptedSlot, string slot);

    /// <summary>Logs a stored run whose slot is not recorded, which a copy on a slot leaves as it is (FDW-8432).</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="executionId">The run.</param>
    /// <param name="slot">This copy's slot.</param>
    [MessageLogging(EventId = 22725, Level = LogLevel.Error,
        Message = "The stored run {executionId} has no slot recorded on its metrics row (accepted by a host off a slot, or the row was not written), so this copy on slot '{slot}' cannot tell whose it is and leaves it as it is; a person decides whether to start it again or close it", ClientMessage = "The stored run {executionId} has no slot recorded on its metrics row (accepted by a host off a slot, or the row was not written), so this copy on slot '{slot}' cannot tell whose it is and leaves it as it is; a person decides whether to start it again or close it")]
    public static partial IGenericMessage RunWithoutSlotLeft(ILogger<T> logger, Guid executionId, string slot);

    /// <summary>Logs stored requests that name no host, which no host takes up (FDW-4084).</summary>
    [MessageLogging(EventId = 22722, Level = LogLevel.Error,
        Message = "{requests} stored pipeline run request(s) name no host (written before the HostId column existed), so no host takes them up and their runs stay as they are; give them a host as scripts/migrations/FDW-4084.md says", ClientMessage = "{requests} stored pipeline run request(s) name no host (written before the HostId column existed), so no host takes them up and their runs stay as they are; give them a host as scripts/migrations/FDW-4084.md says")]
    public static partial IGenericMessage RequestsWithoutHost(ILogger<T> logger, int requests);

    /// <summary>Logs a stored request that could not be removed.</summary>
    [MessageLogging(EventId = 72129, Level = LogLevel.Warning,
        Message = "The stored request of pipeline run {executionId} could not be removed: {reason}", ClientMessage = "The stored request of pipeline run {executionId} could not be removed")]
    public static partial IGenericMessage RequestNotRemoved(ILogger<T> logger, Guid executionId, string? reason);

    /// <summary>Logs that a hosted service does its start work, which needs the operational store, in its StartAsync before the host listens (FDW-8827, FDW-9078).</summary>
    [MessageLogging(EventId = 22728, Level = LogLevel.Information,
        Message = "The host does its start work before it listens: {work}")]
    public static partial IGenericMessage StartWorkAsked(ILogger<T> logger, string work);

    /// <summary>Logs that the run executor does not run because its start work failed (FDW-8827): the host should not have started, and it takes no run from the queue.</summary>
    [MessageLogging(EventId = 22729, Level = LogLevel.Error,
        Message = "The run executor does not run: the runs that were accepted and not started could not be read when the host started", ClientMessage = "The run executor does not run: the runs that were accepted and not started could not be read when the host started")]
    public static partial IGenericMessage ExecutorDoesNotRun(ILogger<T> logger);

    /// <summary>Error: closing a run's open records needs their result code; an empty code is refused.</summary>
    [MessageLogging(EventId = 21800, Level = LogLevel.Error,
        Message = "Closing the open records of run {runId} needs the result code they state, and the code given is empty", ClientMessage = "Closing the open records of run {runId} needs the result code they state, and the code given is empty")]
    public static partial IGenericMessage CloseResultCodeRequired(ILogger<T> logger, Guid runId);

    /// <summary>Error: closing a run's open records needs their reason; an empty reason is refused.</summary>
    [MessageLogging(EventId = 21801, Level = LogLevel.Error,
        Message = "Closing the open records of run {runId} needs the reason they state, and the reason given is empty", ClientMessage = "Closing the open records of run {runId} needs the reason they state, and the reason given is empty")]
    public static partial IGenericMessage CloseMessageRequired(ILogger<T> logger, Guid runId);

    /// <summary>Error: giving up an interrupted run needs the reason; an empty reason is refused.</summary>
    [MessageLogging(EventId = 21802, Level = LogLevel.Error,
        Message = "Giving up an interrupted run needs the reason, and the reason given is empty", ClientMessage = "Giving up an interrupted run needs the reason, and the reason given is empty")]
    public static partial IGenericMessage GiveUpReasonRequired(ILogger<T> logger);

    /// <summary>Logs a stored run left to the live copy.</summary>
    [MessageLogging(EventId = 22730, Level = LogLevel.Information,
        Message = "Run '{executionId}' of pipeline '{pipeline}' is left stored: this copy is not the live one, and the live copy starts it")]
    public static partial IGenericMessage RunLeftForLiveCopy(ILogger<T> logger, Guid executionId, string pipeline);

    /// <summary>Logs a stored run that could not be moved to Triggered.</summary>
    [MessageLogging(EventId = 22737, Level = LogLevel.Warning,
        Message = "Run '{executionId}' of pipeline '{pipeline}' could not be moved to Triggered, so it is not started now and stays stored: {reason}", ClientMessage = "Run '{executionId}' of pipeline '{pipeline}' could not be moved to Triggered, so it is not started now and stays stored")]
    public static partial IGenericMessage RunNotMovedYet(ILogger<T> logger, Guid executionId, string pipeline, string? reason);

    /// <summary>Logs a run that was started elsewhere.</summary>
    [MessageLogging(EventId = 22738, Level = LogLevel.Information,
        Message = "Run '{executionId}' of pipeline '{pipeline}' is '{state}' already, so another starter has it and it is not run again here")]
    public static partial IGenericMessage RunStartedElsewhere(ILogger<T> logger, Guid executionId, string pipeline, string state);

    /// <summary>Logs a run that is in hand already.</summary>
    [MessageLogging(EventId = 22739, Level = LogLevel.Information,
        Message = "Run '{executionId}' of pipeline '{pipeline}' is queued or running here already, so this start adds nothing")]
    public static partial IGenericMessage RunInHandAlready(ILogger<T> logger, Guid executionId, string pipeline);

    /// <summary>Logs the start of a stored run.</summary>
    [MessageLogging(EventId = 22740, Level = LogLevel.Warning,
        Message = "Run '{executionId}' of pipeline '{pipeline}' was accepted and not started, so it is started from its stored request", ClientMessage = "Run '{executionId}' of pipeline '{pipeline}' was accepted and not started, so it is started from its stored request")]
    public static partial IGenericMessage StoredRunStarted(ILogger<T> logger, Guid executionId, string pipeline);

    /// <summary>Logs a stored run that could not be started.</summary>
    [MessageLogging(EventId = 22742, Level = LogLevel.Warning,
        Message = "Run '{executionId}' of pipeline '{pipeline}' could not be started from its stored request and is tried again at the next pass: {reason}", ClientMessage = "Run '{executionId}' of pipeline '{pipeline}' could not be started from its stored request and is tried again at the next pass")]
    public static partial IGenericMessage StoredRunNotStarted(ILogger<T> logger, Guid executionId, string pipeline, string? reason);

    /// <summary>Logs that the stored runs could not be read.</summary>
    [MessageLogging(EventId = 22743, Level = LogLevel.Error,
        Message = "The stored runs could not be read, so none is started in this pass: {reason}", ClientMessage = "The stored runs could not be read, so none is started in this pass")]
    public static partial IGenericMessage StoredRunsNotRead(ILogger<T> logger, string? reason);

    /// <summary>Logs a run taken over from the other slot.</summary>
    [MessageLogging(EventId = 22744, Level = LogLevel.Warning,
        Message = "Run '{executionId}' of pipeline '{pipeline}' was accepted on slot '{acceptedSlot}' and not started; slot '{slot}' is live and takes it over", ClientMessage = "Run '{executionId}' of pipeline '{pipeline}' was accepted on slot '{acceptedSlot}' and not started; slot '{slot}' is live and takes it over")]
    public static partial IGenericMessage RunTakenOver(ILogger<T> logger, Guid executionId, string pipeline, string acceptedSlot, string slot);

    /// <summary>Logs that the takeover time is not set.</summary>
    [MessageLogging(EventId = 22745, Level = LogLevel.Error,
        Message = "The setting '{setting}' is not set to a positive number of seconds, so the runs the other slot accepted and did not start are not taken over", ClientMessage = "The setting '{setting}' is not set to a positive number of seconds, so the runs the other slot accepted and did not start are not taken over")]
    public static partial IGenericMessage SlotTakeoverNotSet(ILogger<T> logger, string setting);

    /// <summary>Logs that the wait before a run of the other slot is taken over could not be read.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="setting">The setting.</param>
    /// <param name="reason">Why it could not be read.</param>
    [MessageLogging(EventId = 22756, Level = LogLevel.Error,
        Message = "The setting '{setting}' could not be read, so the runs the other slot accepted and did not start are not taken over in this pass: {reason}", ClientMessage = "The setting '{setting}' could not be read, so the runs the other slot accepted and did not start are not taken over in this pass")]
    public static partial IGenericMessage SlotTakeoverUnread(ILogger<T> logger, string setting, string reason);

    /// <summary>Logs that the record of a run that ends could not be read.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="executionId">The run.</param>
    /// <param name="reason">Why it could not be read.</param>
    [MessageLogging(EventId = 22759, Level = LogLevel.Warning,
        Message = "The record of run '{executionId}' could not be read as the run ends, so it is not known whether it was closed before; its end is written: {reason}", ClientMessage = "The record of run '{executionId}' could not be read as the run ends, so it is not known whether it was closed before; its end is written")]
    public static partial IGenericMessage EndedRunNotRead(ILogger<T> logger, Guid executionId, string reason);

    /// <summary>Logs a run that could not be taken back.</summary>
    [MessageLogging(EventId = 22746, Level = LogLevel.Warning,
        Message = "Run '{executionId}' cannot be taken back: it is '{state}' and no longer waiting to start", ClientMessage = "Run '{executionId}' cannot be taken back: it is '{state}' and no longer waiting to start")]
    public static partial IGenericMessage RunNotTakenBack(ILogger<T> logger, Guid executionId, string state);

    /// <summary>Logs a stored run left for the next start.</summary>
    [MessageLogging(EventId = 22747, Level = LogLevel.Information,
        Message = "Run '{executionId}' of pipeline '{pipeline}' had not begun when the host stopped: it stays stored and is started from its stored request")]
    public static partial IGenericMessage RunWaitsForNextStart(ILogger<T> logger, Guid executionId, string pipeline);

    /// <summary>Logs a run that ends with the stopped run that started it.</summary>
    [MessageLogging(EventId = 22748, Level = LogLevel.Information,
        Message = "Run '{executionId}' ('{name}') ends with the run that started it, which was stopped")]
    public static partial IGenericMessage RunEndsWithItsParent(ILogger<T> logger, Guid executionId, string name);

    /// <summary>Logs a run that ends with the stopped run it is under.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="executionId">The run.</param>
    /// <param name="name">The run's name.</param>
    /// <param name="stoppedId">The stopped run.</param>
    /// <param name="state">The state the stopped run ended in.</param>
    /// <param name="reason">The reason the stopped run ended.</param>
    [MessageLogging(EventId = 22750, Level = LogLevel.Information,
        Message = "Run '{executionId}' ('{name}') ends with its parent run '{stoppedId}', which ended as {state}: {reason}")]
    public static partial IGenericMessage RunEndsWithStoppedRun(ILogger<T> logger, Guid executionId, string name, Guid stoppedId, string state, string reason);

    /// <summary>Logs a run that still runs after the run that started it has ended.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="executionId">The run.</param>
    /// <param name="name">The run's name.</param>
    /// <param name="stoppedId">The stopped run.</param>
    /// <param name="state">The state the stopped run ended in.</param>
    [MessageLogging(EventId = 22752, Level = LogLevel.Warning,
        Message = "Run '{executionId}' ('{name}') was told to stop and still runs. Its parent run '{stoppedId}' ends as {state} without it", ClientMessage = "Run '{executionId}' ('{name}') was told to stop and still runs. Its parent run '{stoppedId}' ends as {state} without it")]
    public static partial IGenericMessage StoppedRunStillRuns(ILogger<T> logger, Guid executionId, string name, Guid stoppedId, string state);

    /// <summary>Logs that the time a stopped run waits for the runs it started is not set.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="setting">The setting.</param>
    [MessageLogging(EventId = 22753, Level = LogLevel.Error,
        Message = "The setting '{setting}' is not set to a positive number of seconds, so a stopped run does not wait for the runs it started", ClientMessage = "The setting '{setting}' is not set to a positive number of seconds, so a stopped run does not wait for the runs it started")]
    public static partial IGenericMessage ChildStopWaitNotSet(ILogger<T> logger, string setting);

    /// <summary>Logs that the time a stopped run waits for the runs it started could not be read.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="setting">The setting.</param>
    /// <param name="reason">Why it could not be read.</param>
    [MessageLogging(EventId = 22755, Level = LogLevel.Error,
        Message = "The setting '{setting}' could not be read, so a stopped run does not wait for the runs it started: {reason}", ClientMessage = "The setting '{setting}' could not be read, so a stopped run does not wait for the runs it started")]
    public static partial IGenericMessage ChildStopWaitUnread(ILogger<T> logger, string setting, string reason);

    /// <summary>Logs a stop that could not be kept.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="executionId">The run.</param>
    /// <param name="reason">The reason.</param>
    [MessageLogging(EventId = 22754, Level = LogLevel.Error,
        Message = "The stop of run '{executionId}' could not be written to its record: {reason}. If the host is lost before the run has ended, the run may be started again", ClientMessage = "The stop of run '{executionId}' could not be written to its record. If the host is lost before the run has ended, the run may be started again")]
    public static partial IGenericMessage StopNotKept(ILogger<T> logger, Guid executionId, string? reason);

    /// <summary>Logs a stop whose outcome or reason cannot be read.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="executionId">The run.</param>
    [MessageLogging(EventId = 72756, Level = LogLevel.Error,
        Message = "The record of run '{executionId}' has a stop without a known outcome and a reason", ClientMessage = "The record of run '{executionId}' has a stop without a known outcome and a reason")]
    public static partial IGenericMessage StopNotReadable(ILogger<T> logger, Guid executionId);

    /// <summary>Logs a run that is ended with the stop made before its host was lost.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="executionId">The run.</param>
    /// <param name="name">The run's name.</param>
    /// <param name="outcome">The outcome of the stop.</param>
    /// <param name="reason">The reason of the stop.</param>
    [MessageLogging(EventId = 22757, Level = LogLevel.Information,
        Message = "Run '{executionId}' ('{name}') was told to stop before its host was lost ({outcome}: {reason}). It is ended and not started again")]
    public static partial IGenericMessage StoppedRunEnds(ILogger<T> logger, Guid executionId, string name, string outcome, string reason);

    /// <summary>Logs a run left as it is for the next start.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="executionId">The run.</param>
    /// <param name="name">The run's name.</param>
    /// <param name="reason">The reason.</param>
    [MessageLogging(EventId = 22758, Level = LogLevel.Error,
        Message = "Run '{executionId}' ('{name}') is not started again and keeps its request for the next start: its stop could not be read or the run could not be ended: {reason}", ClientMessage = "Run '{executionId}' ('{name}') is not started again and keeps its request for the next start: its stop could not be read or the run could not be ended")]
    public static partial IGenericMessage StoppedRunLeft(ILogger<T> logger, Guid executionId, string name, string? reason);

    /// <summary>Logs an at-once run left alone because its claim is held.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="executionId">The run.</param>
    /// <param name="name">The run's name.</param>
    [MessageLogging(EventId = 22764, Level = LogLevel.Debug,
        Message = "Run '{executionId}' ('{name}') is not in hand here and its claim is held, so another process of this host runs it. It is left alone")]
    public static partial IGenericMessage RunHeldElsewhere(ILogger<T> logger, Guid executionId, string name);

    /// <summary>Logs an at-once run left alone because its claim could not be read.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="executionId">The run.</param>
    /// <param name="name">The run's name.</param>
    /// <param name="reason">The reason.</param>
    [MessageLogging(EventId = 22765, Level = LogLevel.Warning,
        Message = "The claim of run '{executionId}' ('{name}') could not be read, so whether it still runs is not known and it is left alone until the next pass: {reason}", ClientMessage = "The claim of run '{executionId}' ('{name}') could not be read, so whether it still runs is not known and it is left alone until the next pass")]
    public static partial IGenericMessage RunClaimNotRead(ILogger<T> logger, Guid executionId, string name, string? reason);
}
