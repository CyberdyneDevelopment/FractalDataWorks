using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// MessageLogging for the pipeline run scheduler (FDW-3085, FDW-1511): runs that wait for their turn, a run handing its place back
/// while it waits for a pipeline it started, a limit setting that is missing, and a pipeline that states how many of its runs may run at once
/// (FDW-3117), and a run held until a set time (FDW-3129).
/// EventId range: 20988-20993, 22110-22115, 22137, 92163.
/// </summary>
[MessageLoggingTypeCode("PIPELINERUN")]
public static partial class PipelineRunSchedulerLog
{
    /// <summary>Logs a run handing its place back while it waits.</summary>
    [MessageLogging(EventId = 20990, Level = LogLevel.Debug, Message = "A pipeline run is waiting for a pipeline it started and hands its place back")]
    public static partial IGenericMessage PlaceHandedBack(ILogger logger);

    /// <summary>Logs a run taking its place again.</summary>
    [MessageLogging(EventId = 20991, Level = LogLevel.Debug, Message = "A pipeline run that waited takes its place again")]
    public static partial IGenericMessage PlaceTakenAgain(ILogger logger);

    /// <summary>Logs a run that is queued behind others.</summary>
    [MessageLogging(EventId = 20992, Level = LogLevel.Debug, Message = "A pipeline run waits for its turn: {running} running, {waiting} waiting")]
    public static partial IGenericMessage RunWaits(ILogger logger, int running, int waiting);

    /// <summary>Logs a run that got its place.</summary>
    [MessageLogging(EventId = 20993, Level = LogLevel.Debug, Message = "A pipeline run starts: {running} running, {waiting} waiting")]
    public static partial IGenericMessage RunStarts(ILogger logger, int running, int waiting);

    /// <summary>Logs that a limit setting on pipeline runs is missing or not positive.</summary>
    /// <summary>Logs run limits that changed while runs waited or ran, and the runs that wait being tried again under them (FDW-9639).</summary>
    [MessageLogging(EventId = 20994, Level = LogLevel.Information,
        Message = "The pipeline run limits changed to {serverLimit} for the server and {tenantLimit} for the tenant, with {running} running and {waiting} waiting, so the runs that wait are tried again")]
    public static partial IGenericMessage LimitsChanged(ILogger logger, int serverLimit, int tenantLimit, int running, int waiting);

    /// <summary>Logs a pass of the refresh of the run limits that could not read them (FDW-9639); the limits read before stay in force.</summary>
    [MessageLogging(EventId = 70994, Level = LogLevel.Warning,
        Message = "The pipeline run limits could not be read again, so the limits read before stay in force until the next pass")]
    public static partial IGenericMessage LimitsUnread(ILogger logger);

    [MessageLogging(EventId = 20988, Level = LogLevel.Error, Message = "The setting '{settingName}' that limits how many pipeline runs are in flight is missing or not positive, so the run cannot start")]
    public static partial IGenericMessage LimitSettingMissing(ILogger logger, string settingName);

    /// <summary>Logs a run refused because its pipeline already has as many runs as it may have at once.</summary>
    [MessageLogging(EventId = 22110, Level = LogLevel.Warning, Message = "Pipeline '{pipelineName}' already has {limit} runs active, its limit, and its overflow behavior is Refuse, so the run is refused")]
    public static partial IGenericMessage RunRefused(ILogger logger, string pipelineName, int limit);

    /// <summary>Logs a pipeline that does not state a usable number of parallel runs or overflow behavior.</summary>
    [MessageLogging(EventId = 22111, Level = LogLevel.Error, Message = "Pipeline '{pipelineName}' does not state a usable {property}: {reason}, so the run cannot start")]
    public static partial IGenericMessage ParallelismInvalid(ILogger logger, string pipelineName, string property, string reason);

    /// <summary>Logs a run held because its pipeline is at its limit and holds such a run until a set time.</summary>
    [MessageLogging(EventId = 22112, Level = LogLevel.Information, Message = "Pipeline '{pipelineName}' already has {limit} runs active, its limit, and its overflow behavior is DelayedStart, so the run is held until {heldUntil} ({delay})")]
    public static partial IGenericMessage RunHeld(ILogger logger, string pipelineName, int limit, System.DateTimeOffset heldUntil, string delay);

    /// <summary>Logs a held run joining the queue.</summary>
    [MessageLogging(EventId = 22113, Level = LogLevel.Information, Message = "A held run of pipeline '{pipelineName}' reached its time and joins the queue")]
    public static partial IGenericMessage HeldRunDue(ILogger logger, string pipelineName);

    /// <summary>Logs a run held until the time it is due: a run whose start states a later due time, or a run held before a host restart that is held again (FDW-3216).</summary>
    [MessageLogging(EventId = 22115, Level = LogLevel.Information, Message = "A run of pipeline '{pipelineName}' is held until {heldUntil}, the time it is due")]
    public static partial IGenericMessage RunHeldAgain(ILogger logger, string pipelineName, System.DateTimeOffset heldUntil);

    /// <summary>Logs a trigger dropped because the host already holds as many triggers as its setting allows.</summary>
    [MessageLogging(EventId = 22114, Level = LogLevel.Warning, Message = "The ETL host already holds {capacity} pipeline triggers, the number the setting '{settingName}' gives, so the trigger of pipeline '{pipelineName}' is dropped")]
    public static partial IGenericMessage TriggerDropped(ILogger logger, int capacity, string settingName, string pipelineName);

    /// <summary>Logs a trigger the full queue refused whose stored request could not be removed, so it was not answered as taken or as plainly full (FDW-4277).</summary>
    [MessageLogging(EventId = 72137, Level = LogLevel.Error, Message = "The trigger of pipeline '{pipelineName}' was refused because the queue is full, but its stored request could not be removed ({reason}), so the run could start at the next host start")]
    public static partial IGenericMessage RefusedRequestNotForgotten(ILogger logger, string pipelineName, string? reason);

    /// <summary>Logs a trigger offered to a queue that has not been opened, because the host has not started the service that reads the setting that bounds it (FDW-9102).</summary>
    [MessageLogging(EventId = 92163, Level = LogLevel.Error, Message = "The trigger of pipeline '{pipelineName}' was offered to a queue that is not open: the queue takes its size from the setting '{settingName}' when the host starts, and this host has not started it")]
    public static partial IGenericMessage QueueNotOpen(ILogger logger, string pipelineName, string settingName);
}
