using System.Diagnostics.CodeAnalysis;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Scheduling;

/// <summary>
/// MessageLogging for the scheduler evaluation loop.
/// </summary>
/// <remarks>
/// EventId range: 11006-11014, 11021-11022 (band 1, all log lines). The severities are the operational reading of each event, not its
/// position in a sequence: a tick is Trace because it happens on every interval forever and is only
/// wanted when tracing a specific window; a pass that evaluated is Debug because it carries a count
/// worth seeing while diagnosing; start and stop are Information because they bracket the service's
/// life; a failed evaluation is Error because that pass did nothing while the loop kept running;
/// and a loop that ends while the host is still up is Critical, because nothing is scheduling any
/// more and no other message would say so.
/// </remarks>
/// <typeparam name="T">The class that logs.</typeparam>
[ExcludeFromCodeCoverage]
[MessageLoggingTypeCode("FDW")]
public static partial class SchedulerLoopLog<T>
{
    /// <summary>The loop began.</summary>
    [MessageLogging(
        EventId = 11006,
        Level = LogLevel.Information,
        Message = "Scheduler loop started, evaluating every {intervalSeconds}s")]
    public static partial IGenericMessage LoopStarted(ILogger<T> logger, double intervalSeconds);

    /// <summary>The loop ended because the host is stopping.</summary>
    [MessageLogging(
        EventId = 11007,
        Level = LogLevel.Information,
        Message = "Scheduler loop stopped")]
    public static partial IGenericMessage LoopStopped(ILogger<T> logger);

    /// <summary>A tick woke the loop.</summary>
    /// <remarks>
    /// Trace, because this fires on every interval for the life of the process. At any other level
    /// it would bury the messages that matter within minutes.
    /// </remarks>
    [MessageLogging(
        EventId = 11008,
        Level = LogLevel.Trace,
        Message = "Scheduler tick")]
    public static partial IGenericMessage Tick(ILogger<T> logger);

    /// <summary>An evaluation pass finished.</summary>
    [MessageLogging(
        EventId = 11009,
        Level = LogLevel.Debug,
        Message = "Scheduler evaluated {scheduleCount} schedule(s) in {elapsedMs}ms")]
    public static partial IGenericMessage EvaluationCompleted(ILogger<T> logger, int scheduleCount, long elapsedMs);

    /// <summary>An evaluation threw, and the loop continued.</summary>
    /// <remarks>
    /// Error rather than Critical: this pass did nothing, but the loop is still running and the next
    /// pass may well succeed. Reserving Critical for the loop actually ending is what keeps that
    /// level meaningful.
    /// </remarks>
    [MessageLogging(
        EventId = 11010,
        Level = LogLevel.Error,
        Message = "Scheduler evaluation failed; the loop continues", ClientMessage = "Scheduler evaluation failed; the loop continues")]
    public static partial IGenericMessage EvaluationFailed(ILogger<T> logger, System.Exception ex);

    /// <summary>An evaluation took longer than the interval it runs on.</summary>
    /// <remarks>
    /// Warning, because nothing has failed but the schedule is slipping: passes are now back-to-back
    /// and a due schedule fires late. It is the signal that precedes a real problem.
    /// </remarks>
    [MessageLogging(
        EventId = 11011,
        Level = LogLevel.Warning,
        Message = "Scheduler evaluation took {elapsedMs}ms, longer than its {intervalMs}ms interval", ClientMessage = "Scheduler evaluation took {elapsedMs}ms, longer than its {intervalMs}ms interval")]
    public static partial IGenericMessage EvaluationOverran(ILogger<T> logger, long elapsedMs, long intervalMs);

    /// <summary>The loop ended while the host was still running.</summary>
    /// <remarks>
    /// Critical, and the one message here that earns it: nothing is scheduling any more, the process
    /// is otherwise healthy, and no other signal would say so.
    /// </remarks>
    [MessageLogging(
        EventId = 11012,
        Level = LogLevel.Critical,
        Message = "Scheduler loop ended while the host is still running; nothing is being scheduled", ClientMessage = "Scheduler loop ended while the host is still running; nothing is being scheduled")]
    public static partial IGenericMessage LoopEndedUnexpectedly(ILogger<T> logger);

    /// <summary>A pass was skipped because this copy of the app is standby (FDW-5870).</summary>
    /// <remarks>Trace, because a standby copy skips every interval for as long as it stays standby.</remarks>
    [MessageLogging(
        EventId = 11013,
        Level = LogLevel.Trace,
        Message = "Scheduler pass skipped: this copy is standby, and only the live copy evaluates schedules")]
    public static partial IGenericMessage PassSkippedStandby(ILogger<T> logger);

    /// <summary>A pass was skipped because the role of this copy could not be read (FDW-5870).</summary>
    /// <remarks>Warning: nothing says this copy is live, so nothing is scheduled by it until the role can be read.</remarks>
    [MessageLogging(
        EventId = 11014,
        Level = LogLevel.Warning,
        Message = "Scheduler pass skipped: the role of this copy (live or standby) could not be read", ClientMessage = "Scheduler pass skipped: the role of this copy (live or standby) could not be read")]
    public static partial IGenericMessage PassSkippedRoleUnknown(ILogger<T> logger);

    /// <summary>A pass could not do what it set out to, and the loop continues (FDW-7285).</summary>
    /// <remarks>
    /// Error: nothing was scheduled or reconciled by this pass, and no completed line follows it. The code is the cause's own (the load that failed, for one), so the
    /// log says why and not only that. The next pass runs after the interval as it always does.
    /// </remarks>
    [MessageLogging(
        EventId = 11021,
        Level = LogLevel.Error,
        Message = "Scheduler pass did not complete: {code}: {reason}", ClientMessage = "Scheduler pass did not complete: {code}")]
    public static partial IGenericMessage EvaluationNotCompleted(ILogger<T> logger, string? code, string reason);

    /// <summary>A completed pass answered without a schedule it could not read (FDW-8360); said on every pass while the schedule stays unread.</summary>
    [MessageLogging(
        EventId = 11022,
        Level = LogLevel.Warning,
        Message = "Scheduler pass completed without schedule '{name}' ({implementation}), which does not fire: {code}: {reason}", ClientMessage = "Scheduler pass completed without schedule '{name}' ({implementation}), which does not fire: {code}")]
    public static partial IGenericMessage PassLeftOutSchedule(ILogger<T> logger, string name, string implementation, string? code, string reason);
}
