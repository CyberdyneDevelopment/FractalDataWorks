using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Scheduling.Logging;

/// <summary>
/// Messages of the sweep that judges the schedules ExecutionMonitor evaluations watch (FDW-9502).
/// EventId range: 21950-21951 and 91950-91953.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("EMFIRE")]
public static partial class ExecutionMonitorFireSweepLog<T>
{
    /// <summary>Logs a pass of the fire sweep: how many schedules it judged.</summary>
    [MessageLogging(EventId = 21950, Level = LogLevel.Trace, Message = "The fire sweep judged {judged} of the {watched} schedules ExecutionMonitor evaluations watch")]
    public static partial IGenericMessage PassJudged(ILogger<T> logger, int judged, int watched);

    /// <summary>Logs a watched schedule whose row is gone: an evaluation is still attached to it, so there is nothing to judge.</summary>
    [MessageLogging(EventId = 21951, Level = LogLevel.Warning, Message = "Schedule {scheduleId} is watched by an ExecutionMonitor evaluation but has no row; the sweep does not judge it", ClientMessage = "Schedule {scheduleId} is watched by an ExecutionMonitor evaluation but has no row; the sweep does not judge it")]
    public static partial IGenericMessage ScheduleGone(ILogger<T> logger, Guid scheduleId);

    /// <summary>Logs a pass that could not read the schedules to judge.</summary>
    [MessageLogging(EventId = 91950, Level = LogLevel.Error, Message = "The fire sweep could not read the schedules ExecutionMonitor evaluations watch: {reason}", ClientMessage = "The fire sweep could not read the schedules ExecutionMonitor evaluations watch")]
    public static partial IGenericMessage WatchedNotRead(ILogger<T> logger, string? reason);

    /// <summary>Logs a watched schedule whose row or fires could not be read.</summary>
    [MessageLogging(EventId = 91951, Level = LogLevel.Error, Message = "The fire sweep could not read schedule {scheduleId} or its fires: {reason}", ClientMessage = "The fire sweep could not read schedule {scheduleId} or its fires")]
    public static partial IGenericMessage ScheduleNotRead(ILogger<T> logger, Guid scheduleId, string? reason);

    /// <summary>Logs a schedule the evaluations did not judge.</summary>
    [MessageLogging(EventId = 91952, Level = LogLevel.Error, Message = "The ExecutionMonitor evaluations of schedule '{schedule}' did not judge it: {reason}", ClientMessage = "The ExecutionMonitor evaluations of schedule '{schedule}' did not judge it")]
    public static partial IGenericMessage ScheduleNotJudged(ILogger<T> logger, string schedule, string? reason);

    /// <summary>Logs a schedule whose judgment threw; the sweep goes on with the next one.</summary>
    [MessageLogging(EventId = 91953, Level = LogLevel.Error, Message = "Judging schedule {scheduleId} on the fire sweep failed", ClientMessage = "Judging schedule {scheduleId} on the fire sweep failed")]
    public static partial IGenericMessage ScheduleJudgmentFailed(ILogger<T> logger, Exception ex, Guid scheduleId);
}
