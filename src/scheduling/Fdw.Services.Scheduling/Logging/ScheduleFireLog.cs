using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Scheduling.Logging;

/// <summary>Messages of recording a schedule's fire as an execution item and a history row (FDW-9505).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("SCHEDULEFIRES")]
public static partial class ScheduleFireLog<T>
{
    /// <summary>Logs that a fire's execution item was opened and moved to Running.</summary>
    [MessageLogging(EventId = 11274, Level = LogLevel.Debug, Message = "Opened execution item {itemId} for the fire of schedule {scheduleName} due at {dueAt}")]
    public static partial IGenericMessage FireOpened(ILogger<T> logger, string scheduleName, Guid itemId, DateTimeOffset dueAt);

    /// <summary>Logs that a fire's execution item was closed.</summary>
    [MessageLogging(EventId = 11275, Level = LogLevel.Debug, Message = "Closed execution item {itemId} of the fire of schedule {scheduleName} as {state}")]
    public static partial IGenericMessage FireClosed(ILogger<T> logger, string scheduleName, Guid itemId, string state);

    /// <summary>Logs that a fire was recorded in its schedule's history.</summary>
    [MessageLogging(EventId = 11276, Level = LogLevel.Information, Message = "Recorded the fire of schedule {scheduleName} due at {dueAt}: {status}")]
    public static partial IGenericMessage FireRecorded(ILogger<T> logger, string scheduleName, DateTimeOffset dueAt, string status);

    /// <summary>Logs that the fire of a schedule that states no tenant has no execution item, as an item always belongs to a tenant.</summary>
    [MessageLogging(EventId = 11277, Level = LogLevel.Debug, Message = "The fire of schedule {scheduleName} has no execution item: the schedule states no tenant")]
    public static partial IGenericMessage FireNotTracked(ILogger<T> logger, string scheduleName);

    /// <summary>Logs that a fire's execution item could not be opened; the fire goes on without one.</summary>
    [MessageLogging(EventId = 14302, Level = LogLevel.Error, Message = "No execution item was opened for the fire of schedule {scheduleName}; the fire goes on without one: {reason}", ClientMessage = "No execution item was opened for the fire of schedule {scheduleName}; the fire goes on without one")]
    public static partial IGenericMessage FireNotOpened(ILogger<T> logger, string scheduleName, string reason);

    /// <summary>Logs that a fire's execution item could not be closed.</summary>
    [MessageLogging(EventId = 14303, Level = LogLevel.Error, Message = "Execution item {itemId} of the fire of schedule {scheduleName} was not closed: {reason}", ClientMessage = "Execution item {itemId} of the fire of schedule {scheduleName} was not closed")]
    public static partial IGenericMessage FireNotClosed(ILogger<T> logger, string scheduleName, Guid itemId, string reason);

    /// <summary>Logs that a fire ended in a process state that is no ProcessStates option: the outcome is refused, and its item is closed Failed with this line.</summary>
    [MessageLogging(EventId = 94305, Level = LogLevel.Error, Message = "The fire of schedule {scheduleName} ended in a process state that is not one of the ProcessStates options; its execution item {itemId} is closed as failed", ClientMessage = "The fire of schedule {scheduleName} ended in a process state that is not one of the ProcessStates options; its execution item {itemId} is closed as failed")]
    public static partial IGenericMessage FireOutcomeUnknown(ILogger<T> logger, string scheduleName, Guid itemId);

    /// <summary>Logs that a fire's history row could not be written.</summary>
    [MessageLogging(EventId = 14304, Level = LogLevel.Error, Message = "The history row of the fire of schedule {scheduleName} was not written: {reason}", ClientMessage = "The history row of the fire of schedule {scheduleName} was not written")]
    public static partial IGenericMessage HistoryNotWritten(ILogger<T> logger, string scheduleName, string reason);
}
