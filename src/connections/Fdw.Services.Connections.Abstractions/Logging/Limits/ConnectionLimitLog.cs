using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.Abstractions.Logging;

/// <summary>
/// MessageLogging methods for connection limit enforcement operations.
/// EventId range: 7268-7285
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("ABSTRACTIONS6")]
public static partial class ConnectionLimitLog<T>
{
    /// <summary>
    /// Logs when an outbound query is rejected because the rate limit is exceeded.
    /// </summary>
    [MessageLogging(EventId = 151000, Level = LogLevel.Warning,
        Message = "Rate limit exceeded on connection '{connectionId}' — {currentRate} req/s exceeds cap of {maxPerSecond}")]
    public static partial IGenericMessage RateExceeded(
        ILogger<T> logger,
        Guid connectionId,
        double currentRate,
        int maxPerSecond);

    /// <summary>
    /// Logs when a query is cancelled because it exceeded the configured timeout.
    /// </summary>
    [MessageLogging(EventId = 111000, Level = LogLevel.Warning,
        Message = "Query timeout exceeded on connection '{connectionId}' — limit is {timeoutSeconds}s")]
    public static partial IGenericMessage QueryTimeoutExceeded(
        ILogger<T> logger,
        Guid connectionId,
        int timeoutSeconds);

    /// <summary>
    /// Logs when a query is rejected because the result size would exceed the configured cap.
    /// </summary>
    [MessageLogging(EventId = 131000, Level = LogLevel.Warning,
        Message = "Max result size exceeded on connection '{connectionId}' — requested {requestedRows} rows exceeds cap of {maxRows}")]
    public static partial IGenericMessage MaxResultSizeExceeded(
        ILogger<T> logger,
        Guid connectionId,
        int requestedRows,
        int maxRows);

    /// <summary>
    /// Logs when a query is rejected because the concurrency semaphore is at capacity.
    /// </summary>
    [MessageLogging(EventId = 151005, Level = LogLevel.Warning,
        Message = "Concurrency limit reached on connection '{connectionId}' — {currentCount} concurrent queries at cap of {maxConcurrent}")]
    public static partial IGenericMessage ConcurrencyBlocked(
        ILogger<T> logger,
        Guid connectionId,
        int currentCount,
        int maxConcurrent);

    /// <summary>
    /// Logs when a query is rejected because the daily query budget is exhausted.
    /// </summary>
    [MessageLogging(EventId = 151004, Level = LogLevel.Warning,
        Message = "Daily query budget exhausted on connection '{connectionId}' — {queriesUsed} of {maxQueriesPerDay} queries used today")]
    public static partial IGenericMessage DailyQueryBudgetExhausted(
        ILogger<T> logger,
        Guid connectionId,
        long queriesUsed,
        int maxQueriesPerDay);

    /// <summary>
    /// Logs when limit resolution fails for a connection (e.g., limit config record missing).
    /// </summary>
    [MessageLogging(EventId = 61001, Level = LogLevel.Error,
        Message = "Failed to resolve effective limits for connection '{connectionId}': {reason}")]
    public static partial IGenericMessage LimitResolutionFailed(
        ILogger<T> logger,
        Guid connectionId,
        string reason);

    /// <summary>
    /// Logs when a limit check is skipped because no limits are configured.
    /// </summary>
    [MessageLogging(EventId = 11003, Level = LogLevel.Trace,
        Message = "No limits configured for connection '{connectionId}' — skipping enforcement",
        TypeCode = new[] { 'C', 'O', 'N', 'N', 'E', 'C', 'T', 'I', 'O', 'N', 'L', 'I', 'M', 'I', 'T' })]
    public static partial IGenericMessage NoLimitsConfigured(
        ILogger<T> logger,
        Guid connectionId);

    /// <summary>
    /// Logs when the daily limit counter is reset by the nightly job.
    /// </summary>
    [MessageLogging(EventId = 11004, Level = LogLevel.Information,
        Message = "Daily limit counters reset for {connectionCount} connections",
        TypeCode = new[] { 'C', 'O', 'N', 'N', 'E', 'C', 'T', 'I', 'O', 'N', 'L', 'I', 'M', 'I', 'T' })]
    public static partial IGenericMessage DailyCountersReset(
        ILogger<T> logger,
        int connectionCount);

    /// <summary>
    /// Logs when the daily-limit reset job's delay is cancelled by host shutdown (a clean, expected exit).
    /// </summary>
    [MessageLogging(EventId = 11005, Level = LogLevel.Debug,
        Message = "Daily limit reset job cancelled during host shutdown",
        TypeCode = new[] { 'C', 'O', 'N', 'N', 'E', 'C', 'T', 'I', 'O', 'N', 'L', 'I', 'M', 'I', 'T' })]
    public static partial IGenericMessage ResetJobCancelledDuringShutdown(
        ILogger<T> logger,
        Exception ex);

    /// <summary>
    /// Logs when daily counter persistence to the DB fails.
    /// </summary>
    [MessageLogging(EventId = 71001, Level = LogLevel.Error,
        Message = "Failed to persist daily limit counter for connection '{connectionId}'")]
    public static partial IGenericMessage DailyCounterPersistFailed(
        ILogger<T> logger,
        Exception ex,
        Guid connectionId);

    /// <summary>
    /// Logs when the caller's own token cancelled an operation (FDW-6064). A cancel is not a failure: the gateway returns a cancelled result, which
    /// carries the cancelled code (10010), and this band 1 line is its reason. It was 90001, Internal, while a cancel was returned as a failure.
    /// </summary>
    [MessageLogging(EventId = 11009, Level = LogLevel.Information,
        Message = "Operation on connection '{connectionId}' was cancelled by its caller")]
    public static partial IGenericMessage OperationCancelled(
        ILogger<T> logger,
        Guid connectionId);

    /// <summary>
    /// Logs when an operation ended in a cancellation that neither the caller's token nor the gateway's own timeout asked for (FDW-6064). It is not the
    /// caller's cancel, so it is not returned as one: something under the gateway gave up on its own, and the operation failed.
    /// </summary>
    [MessageLogging(EventId = 90002, Level = LogLevel.Error,
        Message = "Operation on connection '{connectionId}' was cancelled although neither its caller nor its timeout asked for it")]
    public static partial IGenericMessage CancelledWithoutRequest(
        ILogger<T> logger,
        Guid connectionId);

    /// <summary>
    /// Logs when a query timed out and no timeout limit was resolvable for context.
    /// </summary>
    [MessageLogging(EventId = 81006, Level = LogLevel.Warning,
        Message = "Query timeout exceeded on connection '{connectionId}' (no configured limit resolved for details)")]
    public static partial IGenericMessage QueryTimeoutExceededNoLimit(
        ILogger<T> logger,
        Guid connectionId);
}
