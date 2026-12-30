using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Scheduling.Logging;

/// <summary>
/// Messages of choosing where a schedule's fires are sent.
/// EventId range: 27480-27489.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("SCHEDULEDISPATCH")]
public static partial class ScheduleDispatchLog<T>
{
    /// <summary>Logs that a schedule's fires go over the connection the schedule names.</summary>
    [MessageLogging(EventId = 27480, Level = LogLevel.Debug, Message = "Schedule {scheduleName} sends its fires over connection '{connectionName}', which it names")]
    public static partial IGenericMessage NamedConnection(ILogger<T> logger, string scheduleName, string connectionName);

    /// <summary>Logs that a schedule names no connection, so its fires go over the scheduler host's default.</summary>
    [MessageLogging(EventId = 27481, Level = LogLevel.Debug, Message = "Schedule {scheduleName} names no connection; its fires go over this host's PipelineJobDispatch connection")]
    public static partial IGenericMessage DefaultConnection(ILogger<T> logger, string scheduleName);

    /// <summary>Logs that the connection a schedule states is blank or longer than a connection name can be.</summary>
    [MessageLogging(EventId = 27482, Level = LogLevel.Error,
        Message = "Schedule {scheduleName} states a DispatchConnectionName that is blank or longer than {length} characters; state a connection or leave it null", ClientMessage = "Schedule {scheduleName} states a DispatchConnectionName that is blank or longer than {length} characters; state a connection or leave it null")]
    public static partial IGenericMessage ConnectionNameNotUsable(ILogger<T> logger, string scheduleName, int length);
}
