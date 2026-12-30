using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Scheduling.Endpoints;

/// <summary>The coded messages the scheduling endpoints answer a refusal or a fault with: one per reason, each with the client text it shows (FDW-2335).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("SCHEDANSWERS")]
public static partial class SchedulingAnswerLog<T>
{

    /// <summary>Logs that Toggle schedule was not found, or is not visible to the caller.</summary>
    [MessageLogging(EventId = 30001, Level = LogLevel.Warning, Message = "Toggle schedule was not found, or is not visible to the caller", ClientMessage = "Toggle schedule was not found")]
    public static partial IGenericMessage ToggleScheduleTogglescheduleNotFound(ILogger<T> logger);

    /// <summary>Logs that a schedule to fire was not found, or is not visible to the caller (FDW-8219).</summary>
    [MessageLogging(EventId = 30002, Level = LogLevel.Warning, Message = "Schedule '{name}' to fire was not found, or is not visible to the caller", ClientMessage = "Schedule '{name}' was not found")]
    public static partial IGenericMessage FireScheduleNotFound(ILogger<T> logger, string name);

    /// <summary>Logs that a disabled schedule was asked to fire and was refused (FDW-8219).</summary>
    [MessageLogging(EventId = 40001, Level = LogLevel.Warning, Message = "Schedule '{name}' is disabled and was not fired", ClientMessage = "Schedule '{name}' is disabled; enable it to fire it")]
    public static partial IGenericMessage FireScheduleDisabled(ILogger<T> logger, string name);

    /// <summary>Logs that a schedule could not be fired because the host has no single scheduling engine (FDW-8219).</summary>
    [MessageLogging(EventId = 60001, Level = LogLevel.Error, Message = "Schedule '{name}' was not fired: the host's configuration gives it {count} schedulers, and a fire needs exactly one", ClientMessage = "Schedule '{name}' could not be fired: the scheduler host is not configured with exactly one scheduler")]
    public static partial IGenericMessage FireSchedulerNotOne(ILogger<T> logger, string name, int count);

    /// <summary>Logs that a schedule event was raised with no name (FDW-8220).</summary>
    [MessageLogging(EventId = 20001, Level = LogLevel.Warning, Message = "A schedule event was raised with no event name", ClientMessage = "State the name of the event to raise")]
    public static partial IGenericMessage ScheduleEventNameMissing(ILogger<T> logger);

    /// <summary>Logs that a schedule event was raised, and how many enabled schedules wait for it (FDW-8220).</summary>
    [MessageLogging(EventId = 10001, Level = LogLevel.Information, Message = "Schedule event '{eventName}' was raised; {count} enabled schedule(s) wait for it")]
    public static partial IGenericMessage ScheduleEventRaised(ILogger<T> logger, string eventName, int count);

    /// <summary>Logs that a schedule event fired nothing because the host has no single scheduling engine (FDW-8220).</summary>
    [MessageLogging(EventId = 60002, Level = LogLevel.Error, Message = "Schedule event '{eventName}' fired nothing: the host's configuration gives it {count} schedulers, and a fire needs exactly one", ClientMessage = "Event '{eventName}' could not fire its schedules: the scheduler host is not configured with exactly one scheduler")]
    public static partial IGenericMessage ScheduleEventSchedulerNotOne(ILogger<T> logger, string eventName, int count);
}
