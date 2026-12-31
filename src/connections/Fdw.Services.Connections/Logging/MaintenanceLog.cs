using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.Logging;

/// <summary>
/// MessageLogging for running a maintenance command on a database (FDW-10372), shared by the SQL connections.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("MAINTENANCE")]
public static partial class MaintenanceLog<T>
{
    /// <summary>One statement of a command is about to run.</summary>
    [MessageLogging(EventId = 11000, Level = LogLevel.Debug, Message = "{commandType} on connection '{connectionName}': {action} of {target} starts")]
    public static partial IGenericMessage Running(ILogger<T> logger, string commandType, string connectionName, string action, string target);

    /// <summary>One piece of the work is done.</summary>
    [MessageLogging(EventId = 11001, Level = LogLevel.Information, Message = "{commandType} on connection '{connectionName}': {action} of {target} done")]
    public static partial IGenericMessage Done(ILogger<T> logger, string commandType, string connectionName, string action, string target);

    /// <summary>A command was cancelled between two statements.</summary>
    [MessageLogging(EventId = 11002, Level = LogLevel.Warning, Message = "{commandType} on connection '{connectionName}' was cancelled after {done} of {total}",
        ClientMessage = "{commandType} on connection '{connectionName}' was cancelled after {done} of {total}")]
    public static partial IGenericMessage Cancelled(ILogger<T> logger, string commandType, string connectionName, int done, int total);

    /// <summary>A command is refused before it runs.</summary>
    [MessageLogging(EventId = 21000, Level = LogLevel.Warning, Message = "{commandType} is refused on connection '{connectionName}': {problem}",
        ClientMessage = "{commandType} is refused on connection '{connectionName}': {problem}")]
    public static partial IGenericMessage Refused(ILogger<T> logger, string commandType, string connectionName, string problem);

    /// <summary>The database of the connection has no translation of a command.</summary>
    [MessageLogging(EventId = 21001, Level = LogLevel.Error, Message = "{commandType} is not supported by the database of connection '{connectionName}'",
        ClientMessage = "{commandType} is not supported by the database of connection '{connectionName}'")]
    public static partial IGenericMessage NotSupported(ILogger<T> logger, string commandType, string connectionName);

    /// <summary>The database answered that a piece of the work cannot be done, so nothing ran.</summary>
    [MessageLogging(EventId = 21002, Level = LogLevel.Error, Message = "{commandType} ran nothing on connection '{connectionName}': {target} {problem}",
        ClientMessage = "{commandType} ran nothing on connection '{connectionName}': {target} {problem}")]
    public static partial IGenericMessage CannotBeDone(ILogger<T> logger, string commandType, string connectionName, string target, string problem);

    /// <summary>Some statements of a command failed; the others ran.</summary>
    [MessageLogging(EventId = 71000, Level = LogLevel.Error, Message = "{commandType} on connection '{connectionName}' failed for {failed} of {total}: {targets}",
        ClientMessage = "{commandType} on connection '{connectionName}' failed for {failed} of {total}: {targets}")]
    public static partial IGenericMessage StatementsFailed(ILogger<T> logger, string commandType, string connectionName, int failed, int total, string targets);

    /// <summary>A translator's query answered a row with no target or no action.</summary>
    [MessageLogging(EventId = 91000, Level = LogLevel.Error, Message = "The plan of {commandType} on connection '{connectionName}' has a row with no target or no action",
        ClientMessage = "The plan of {commandType} on connection '{connectionName}' has a row with no target or no action")]
    public static partial IGenericMessage PlanUnreadable(ILogger<T> logger, string commandType, string connectionName);
}
