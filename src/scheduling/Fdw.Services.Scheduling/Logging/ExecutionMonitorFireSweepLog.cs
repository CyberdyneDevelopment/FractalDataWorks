using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Scheduling.Logging;

/// <summary>
/// Messages of the sweep that judges the schedules ExecutionMonitor evaluations watch (FDW-9502).
/// EventId range: 21950-21951 and 91950-91953.
/// </summary>
[MessageLoggingTypeCode("EMFIRE")]
public static partial class ExecutionMonitorFireSweepLog
{
    /// <summary>Logs a pass of the fire sweep: how many schedules it judged.</summary>
    [MessageLogging(EventId = 21950, Level = LogLevel.Trace, Message = "The fire sweep judged {judged} of the {watched} schedules ExecutionMonitor evaluations watch")]
    public static partial IGenericMessage PassJudged(ILogger logger, int judged, int watched);

    /// <summary>Logs a watched schedule whose row is gone: an evaluation is still attached to it, so there is nothing to judge.</summary>
    [MessageLogging(EventId = 21951, Level = LogLevel.Warning, Message = "Schedule {scheduleId} is watched by an ExecutionMonitor evaluation but has no row; the sweep does not judge it")]
    public static partial IGenericMessage ScheduleGone(ILogger logger, Guid scheduleId);

    /// <summary>Logs a pass that could not read the schedules to judge.</summary>
    [MessageLogging(EventId = 91950, Level = LogLevel.Error, Message = "The fire sweep could not read the schedules ExecutionMonitor evaluations watch: {reason}")]
    public static partial IGenericMessage WatchedNotRead(ILogger logger, string? reason);

    /// <summary>Logs a watched schedule whose row or fires could not be read.</summary>
    [MessageLogging(EventId = 91951, Level = LogLevel.Error, Message = "The fire sweep could not read schedule {scheduleId} or its fires: {reason}")]
    public static partial IGenericMessage ScheduleNotRead(ILogger logger, Guid scheduleId, string? reason);

    /// <summary>Logs a schedule the evaluations did not judge.</summary>
    [MessageLogging(EventId = 91952, Level = LogLevel.Error, Message = "The ExecutionMonitor evaluations of schedule '{schedule}' did not judge it: {reason}")]
    public static partial IGenericMessage ScheduleNotJudged(ILogger logger, string schedule, string? reason);

    /// <summary>Logs a schedule whose judgment threw; the sweep goes on with the next one.</summary>
    [MessageLogging(EventId = 91953, Level = LogLevel.Error, Message = "Judging schedule {scheduleId} on the fire sweep failed")]
    public static partial IGenericMessage ScheduleJudgmentFailed(ILogger logger, Exception ex, Guid scheduleId);
}
