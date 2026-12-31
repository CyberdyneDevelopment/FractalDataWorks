using Microsoft.Extensions.Logging;
using Fdw.Messages;
using Fdw.MessageLogging;

namespace Fdw.Services.Scheduling.Abstractions.Logging;

/// <summary>
/// Static logger class for Scheduling operations using MessageLogging infrastructure.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("SCHEDULING")]
public static partial class SchedulingLogger<T>
{
    /// <summary>
    /// Logs when a job has been successfully scheduled.
    /// </summary>
    [MessageLogging(EventId = 11000, Level = LogLevel.Information, Message = "Job has been scheduled successfully")]
    public static partial IGenericMessage JobScheduled(ILogger<T> logger);

    /// <summary>
    /// Logs when a job has been successfully scheduled with job identifier.
    /// </summary>
    [MessageLogging(EventId = 11001, Level = LogLevel.Information, Message = "Job '{jobId}' has been scheduled successfully")]
    public static partial IGenericMessage JobScheduled(ILogger<T> logger, string jobId);

    /// <summary>
    /// Logs when a scheduled job execution has failed.
    /// </summary>
    [MessageLogging(EventId = 91000, Level = LogLevel.Error, Message = "Scheduled job execution failed", ClientMessage = "Scheduled job execution failed")]
    public static partial IGenericMessage JobFailed(ILogger<T> logger);

    /// <summary>
    /// Logs when a scheduled job execution has failed with details.
    /// </summary>
    [MessageLogging(EventId = 91001, Level = LogLevel.Error, Message = "Job '{jobId}' failed: {reason}", ClientMessage = "Job '{jobId}' failed")]
    public static partial IGenericMessage JobFailed(ILogger<T> logger, string jobId, string reason);

    /// <summary>
    /// Logs when a scheduled job has completed successfully.
    /// </summary>
    [MessageLogging(EventId = 11002, Level = LogLevel.Information, Message = "Scheduled job completed successfully")]
    public static partial IGenericMessage JobCompleted(ILogger<T> logger);

    /// <summary>
    /// Logs when a scheduled job has completed successfully with details.
    /// </summary>
    [MessageLogging(EventId = 11003, Level = LogLevel.Information, Message = "Job '{jobId}' completed successfully in {durationMs}ms")]
    public static partial IGenericMessage JobCompleted(ILogger<T> logger, string jobId, long durationMs);

    /// <summary>
    /// Logs when a cron expression is required.
    /// </summary>
    [MessageLogging(EventId = 20000, Level = LogLevel.Warning, Message = "Cron expression is required and must be provided in the '{key}' configuration key", ClientMessage = "Cron expression is required and must be provided in the '{key}' configuration key")]
    public static partial IGenericMessage CronExpressionRequired(ILogger<T> logger, string key);

    /// <summary>
    /// Logs when a cron expression has an invalid format.
    /// </summary>
    [MessageLogging(EventId = 21014, Level = LogLevel.Warning, Message = "Invalid cron expression format: {errorMessage}. Expression: '{expression}'", ClientMessage = "Invalid cron expression format")]
    public static partial IGenericMessage InvalidCronExpressionFormat(ILogger<T> logger, string errorMessage, string expression);

    /// <summary>
    /// Logs when a cron expression is invalid.
    /// </summary>
    [MessageLogging(EventId = 21015, Level = LogLevel.Warning, Message = "Invalid cron expression: {errorMessage}. Expression: '{expression}'", ClientMessage = "Invalid cron expression")]
    public static partial IGenericMessage InvalidCronExpression(ILogger<T> logger, string errorMessage, string expression);

    /// <summary>
    /// Logs when a cron expression will never execute.
    /// </summary>
    [MessageLogging(EventId = 21018, Level = LogLevel.Warning, Message = "Cron expression '{expression}' will never execute. Verify the expression is not in the past or misconfigured", ClientMessage = "The cron expression will never execute. Verify the expression is not in the past or misconfigured")]
    public static partial IGenericMessage CronExpressionWillNeverExecute(ILogger<T> logger, string expression);

    /// <summary>
    /// Logs when cron expression validation fails.
    /// </summary>
    [MessageLogging(EventId = 21019, Level = LogLevel.Error, Message = "Cron expression validation failed: {errorMessage}. Expression: '{expression}'", ClientMessage = "Cron expression validation failed")]
    public static partial IGenericMessage CronExpressionValidationFailed(ILogger<T> logger, string errorMessage, string expression);

    // The other numbers from 21000 to 21037 and from 91002 to 91004 were trigger validation and next-run calculation messages, removed with that code
    // (FDW-2078). Retired numbers are never reused.

    /// <summary>
    /// Traces a scheduling command instance being constructed.
    /// </summary>
    [MessageLogging(EventId = 11004, Level = LogLevel.Trace, Message = "Scheduling command '{commandId}' of type '{commandType}' created in category '{category}'")]
    public static partial IGenericMessage CommandCreated(ILogger<T> logger, Guid commandId, string commandType, string category);
}
