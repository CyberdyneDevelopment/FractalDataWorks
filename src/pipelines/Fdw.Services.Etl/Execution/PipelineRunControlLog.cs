using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// MessageLogging for cancelling, pausing and resuming a pipeline run (FDW-2950).
/// EventId ranges: 10992-10999 (a run was told, ended as cancelled, ran out of time or states no time limit), 40994-40997 (the request does not fit the run's state, 409);
/// the outcome a run that ended hands to whoever waits on it (FDW-6065): 11037 (cancelled, band 1), 70805 (failed), 80801 (interrupted by the host's stop, transient).
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("PIPELINERUN")]
public static partial class PipelineRunControlLog<T>
{
    /// <summary>Logs a run told to stop.</summary>
    [MessageLogging(EventId = 10994, Level = LogLevel.Information, Message = "Pipeline run {executionId} was told to stop")]
    public static partial IGenericMessage CancelRequested(ILogger<T> logger, Guid executionId);

    /// <summary>Logs a run told to hold.</summary>
    [MessageLogging(EventId = 10995, Level = LogLevel.Information, Message = "Pipeline run {executionId} was told to pause")]
    public static partial IGenericMessage PauseRequested(ILogger<T> logger, Guid executionId);

    /// <summary>Logs a paused run released.</summary>
    [MessageLogging(EventId = 10996, Level = LogLevel.Information, Message = "Pipeline run {executionId} was told to resume")]
    public static partial IGenericMessage ResumeRequested(ILogger<T> logger, Guid executionId);

    /// <summary>Logs a run that ended as cancelled because a person cancelled it.</summary>
    [MessageLogging(EventId = 10997, Level = LogLevel.Information, Message = "Pipeline run {executionId} of pipeline '{pipelineName}' ended as cancelled")]
    public static partial IGenericMessage RunCancelled(ILogger<T> logger, Guid executionId, string pipelineName);

    /// <summary>
    /// Logs a run that ended as cancelled because a person cancelled it, with the cancellation the run observed (FDW-5189). <see cref="RunCancelled"/>
    /// stays as it was for callers that have no exception.
    /// </summary>
    [MessageLogging(EventId = 10992, Level = LogLevel.Information, Message = "Pipeline run {executionId} of pipeline '{pipelineName}' ended as cancelled")]
    public static partial IGenericMessage RunCancelledObserved(ILogger<T> logger, Exception ex, Guid executionId, string pipelineName);

    /// <summary>Logs a run cancelled while it waited for its place, before it ran (FDW-5189).</summary>
    [MessageLogging(EventId = 10993, Level = LogLevel.Information, Message = "Pipeline run {executionId} of pipeline '{pipelineName}' was cancelled while it waited to run")]
    public static partial IGenericMessage RunCancelledWhileWaiting(ILogger<T> logger, Exception ex, Guid executionId, string pipelineName);

    /// <summary>Logs a run stopped because its time limit passed (FDW-3805).</summary>
    [MessageLogging(EventId = 10998, Level = LogLevel.Warning,
        Message = "Pipeline run {executionId} of pipeline '{pipelineName}' exceeded the {timeoutSeconds} second timeout of {statedBy} and is being stopped", ClientMessage = "Pipeline run {executionId} of pipeline '{pipelineName}' exceeded the {timeoutSeconds} second timeout of {statedBy} and is being stopped")]
    public static partial IGenericMessage RunTimedOut(ILogger<T> logger, Guid executionId, string pipelineName, int timeoutSeconds, string statedBy);

    /// <summary>Logs a scheduled run whose schedule states no timeout, so the run has no time limit (FDW-3805).</summary>
    [MessageLogging(EventId = 10999, Level = LogLevel.Information,
        Message = "Schedule '{scheduleName}' states no timeout: pipeline run {executionId} of '{pipelineName}' has no time limit")]
    public static partial IGenericMessage RunHasNoTimeLimit(ILogger<T> logger, string scheduleName, Guid executionId, string pipelineName);

    /// <summary>
    /// Logs the cancelled outcome a run that a person cancelled, or a threshold stopped, hands to whoever waits on it (FDW-6065). Both end the run Cancelled, so the waiter
    /// is told the run was cancelled, not that it failed.
    /// </summary>
    [MessageLogging(EventId = 11037, Level = LogLevel.Information,
        Message = "Pipeline run {executionId} of pipeline '{pipelineName}' ended {endState} ({resultCode}); whoever waits on it is told it was cancelled")]
    public static partial IGenericMessage RunEndedCancelledForWaiter(ILogger<T> logger, Guid executionId, string pipelineName, string endState, string resultCode);

    /// <summary>
    /// Logs the failed outcome a run that did not succeed hands to whoever waits on it (FDW-6065): a run the waiter depends on failed, with the code and the message
    /// its record was closed with. A run that passed its time limit is handed up this way too.
    /// </summary>
    [MessageLogging(EventId = 70805, Level = LogLevel.Warning,
        Message = "Pipeline run {executionId} of pipeline '{pipelineName}' ended {resultCode}: {reason}", ClientMessage = "Pipeline run {executionId} of pipeline '{pipelineName}' ended {resultCode}: {reason}")]
    public static partial IGenericMessage RunEndedFailedForWaiter(ILogger<T> logger, Guid executionId, string pipelineName, string resultCode, string reason);

    /// <summary>
    /// Logs the outcome a run the host's stop cut off hands to whoever waits on it (FDW-6065): it is Interrupted, kept to be started again, so the waiter is told of a
    /// transient failure (503), not of a cancel.
    /// </summary>
    [MessageLogging(EventId = 80801, Level = LogLevel.Warning,
        Message = "Pipeline run {executionId} of pipeline '{pipelineName}' was interrupted by the host's stop; it is kept to be started again", ClientMessage = "Pipeline run {executionId} of pipeline '{pipelineName}' was interrupted by the host's stop; it is kept to be started again")]
    public static partial IGenericMessage RunInterruptedForWaiter(ILogger<T> logger, Guid executionId, string pipelineName);

    /// <summary>Logs a request for a run this host does not hold.</summary>
    [MessageLogging(EventId = 40994, Level = LogLevel.Warning,
        Message = "Pipeline run {executionId} cannot be told to {action}: this host holds no such run",
        ClientMessage = "The run cannot be told to {action}: it has not started, it has finished, or it is held by another host")]
    public static partial IGenericMessage RunNotHeld(ILogger<T> logger, Guid executionId, string action);

    /// <summary>Logs a request for a run that ended, and was let go, between being found and being told (FDW-5189).</summary>
    [MessageLogging(EventId = 40997, Level = LogLevel.Warning,
        Message = "Pipeline run {executionId} cannot be told to {action}: it ended while it was being told",
        ClientMessage = "The run cannot be told to {action}: it has just finished")]
    public static partial IGenericMessage RunEndedWhileTold(ILogger<T> logger, Exception ex, Guid executionId, string action);

    /// <summary>Logs a pause of a run that is already paused.</summary>
    [MessageLogging(EventId = 40995, Level = LogLevel.Warning,
        Message = "Pipeline run {executionId} is already paused",
        ClientMessage = "The run is already paused")]
    public static partial IGenericMessage AlreadyPaused(ILogger<T> logger, Guid executionId);

    /// <summary>Logs a resume of a run that is not paused.</summary>
    [MessageLogging(EventId = 40996, Level = LogLevel.Warning,
        Message = "Pipeline run {executionId} is not paused",
        ClientMessage = "The run is not paused")]
    public static partial IGenericMessage NotPaused(ILogger<T> logger, Guid executionId);
}
