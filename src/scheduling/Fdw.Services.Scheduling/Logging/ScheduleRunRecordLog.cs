using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Scheduling.Logging;

/// <summary>Messages of recording a fire on its schedule (FDW-4598).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("SCHEDULERUNS")]
public static partial class ScheduleRunRecordLog<T>
{
    /// <summary>Logs that a fire was recorded on the schedule's current row.</summary>
    [MessageLogging(EventId = 11060, Level = LogLevel.Debug, Message = "Recorded the fire of schedule {scheduleId}: status {status}, next run {nextRunTime}")]
    public static partial IGenericMessage Recorded(ILogger<T> logger, Guid scheduleId, string status, DateTimeOffset? nextRunTime);

    /// <summary>Logs that no current row of the schedule took the update: the schedule's current row is not there (Missing).</summary>
    /// <remarks>Why apart from <see cref="RowsRecordedMany"/> (FDW-7829): one number covered both reasons, which are different failures, so neither had a band.</remarks>
    [MessageLogging(EventId = 34310, Level = LogLevel.Error, Message = "The fire of schedule {scheduleId} was not recorded: no current row took the update", ClientMessage = "The fire of schedule {scheduleId} was not recorded: no current row took the update")]
    public static partial IGenericMessage NoRowRecorded(ILogger<T> logger, Guid scheduleId);

    /// <summary>Logs that more than one current row of the schedule took the update, where exactly one is expected (Internal).</summary>
    [MessageLogging(EventId = 94310, Level = LogLevel.Error, Message = "The fire of schedule {scheduleId} was recorded on {rows} current rows, and exactly one is expected", ClientMessage = "The fire of schedule {scheduleId} was recorded on {rows} current rows, and exactly one is expected")]
    public static partial IGenericMessage RowsRecordedMany(ILogger<T> logger, Guid scheduleId, int rows);

    /// <summary>Logs that the configuration store could not be reached to record a fire: a dependency.</summary>
    [MessageLogging(EventId = 71007, Level = LogLevel.Error, Message = "The fire of schedule {scheduleId} was not recorded: the configuration store is not available: {reason}", ClientMessage = "The fire of schedule {scheduleId} was not recorded: the configuration store is not available")]
    public static partial IGenericMessage StoreUnavailable(ILogger<T> logger, Guid scheduleId, string reason);
}
