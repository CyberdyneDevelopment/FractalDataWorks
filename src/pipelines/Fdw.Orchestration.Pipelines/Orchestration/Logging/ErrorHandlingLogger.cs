using Microsoft.Extensions.Logging;
using Fdw.Messages;
using Fdw.MessageLogging;

namespace Fdw.Orchestration.Logging;

/// <summary>
/// Message logging for error handling operations.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("ORCHESTRATION")]
public static partial class ErrorHandlingLogger<T>
{
    /// <summary>Logs when a step fails and stops orchestration.</summary>
    [MessageLogging(EventId = 91000, Level = LogLevel.Error, Message = "Step '{stepId}' failed: {errorMessage}", ClientMessage = "Step '{stepId}' failed")]
    public static partial IGenericMessage StepFailedStopOnError(ILogger<T> logger, string stepId, string errorMessage);

    /// <summary>Logs when a step fails but orchestration continues.</summary>
    [MessageLogging(EventId = 91001, Level = LogLevel.Warning, Message = "Skipped failed item in step '{stepId}': {errorMessage}", ClientMessage = "Skipped failed item in step '{stepId}'")]
    public static partial IGenericMessage StepFailedSkipAndContinue(ILogger<T> logger, string stepId, string errorMessage);

    /// <summary>Logs when a step attempt fails and will retry.</summary>
    [MessageLogging(EventId = 91002, Level = LogLevel.Warning, Message = "Step '{stepId}' attempt {attemptNumber} failed: {errorMessage}", ClientMessage = "Step '{stepId}' attempt {attemptNumber} failed")]
    public static partial IGenericMessage StepAttemptFailed(ILogger<T> logger, string stepId, int attemptNumber, string errorMessage);

    /// <summary>Logs when a failed item is redirected to dead letter.</summary>
    [MessageLogging(EventId = 91003, Level = LogLevel.Warning, Message = "Redirected failed item from step '{stepId}' to dead letter: {errorMessage}", ClientMessage = "Redirected failed item from step '{stepId}' to dead letter")]
    public static partial IGenericMessage RedirectedToDeadLetter(ILogger<T> logger, string stepId, string errorMessage);

    /// <summary>Logs when a step fails and triggers compensation.</summary>
    [MessageLogging(EventId = 91004, Level = LogLevel.Error, Message = "Step '{stepId}' failed, triggering compensation: {errorMessage}", ClientMessage = "Step '{stepId}' failed, triggering compensation")]
    public static partial IGenericMessage StepFailedTriggeringCompensation(ILogger<T> logger, string stepId, string errorMessage);
}
