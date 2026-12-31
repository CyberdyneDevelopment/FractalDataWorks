using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.EtlGateway;

/// <summary>
/// MessageLogging for the ETL gateway (FDW-1479): why a script or a maintenance command is refused, and how a run went.
/// EventId range: 20980–20983, 20986–20987, 20989, 70988, 101415; log lines 11006–11007 (band 1).
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("ETLGATEWAY")]
public static partial class EtlGatewayLog<T>
{
    /// <summary>Logs a command that is unsound before any store is reached.</summary>
    [MessageLogging(EventId = 20980, Level = LogLevel.Warning, Message = "The {command} for data store '{dataStore}' is refused: {problem}",
        ClientMessage = "The {command} for data store '{dataStore}' is refused: {problem}")]
    public static partial IGenericMessage CommandInvalid(ILogger<T> logger, string dataStore, string command, string problem);

    /// <summary>Logs a script for a store the host declares.</summary>
    [MessageLogging(EventId = 20981, Level = LogLevel.Error, Message = "Data store '{dataStore}' is declared by the host, which takes no scripts: the {command} is refused",
        ClientMessage = "Data store '{dataStore}' is declared by the host, which takes no scripts: the {command} is refused")]
    public static partial IGenericMessage HostStoreRefused(ILogger<T> logger, string dataStore, string command);

    /// <summary>Logs a script for a stored data store the platform keeps its own rows in (FDW-10819).</summary>
    [MessageLogging(EventId = 101416, Level = LogLevel.Error, Message = "Data store '{dataStore}' holds the platform's own rows, and the platform takes no scripts: the {command} is refused",
        ClientMessage = "Data store '{dataStore}' holds the platform's own rows, and the platform takes no scripts: the {command} is refused")]
    public static partial IGenericMessage PlatformStoreRefused(ILogger<T> logger, string dataStore, string command);

    /// <summary>Logs a script for a store whose connection has no script extension on this host.</summary>
    [MessageLogging(EventId = 20982, Level = LogLevel.Error, Message = "Data store '{dataStore}' does not take scripts on this host: its connection has no script extension here, so the {command} is refused",
        ClientMessage = "Data store '{dataStore}' does not take scripts on this host: its connection has no script extension here, so the {command} is refused")]
    public static partial IGenericMessage NotSupported(ILogger<T> logger, string dataStore, string command);

    /// <summary>Logs a script for a store whose connection cannot keep it inside its own database (FDW-10829).</summary>
    [MessageLogging(EventId = 101417, Level = LogLevel.Error, Message = "Data store '{dataStore}' takes no scripts: its connection cannot keep a script inside its own database, so the {command} is refused",
        ClientMessage = "Data store '{dataStore}' takes no scripts: its connection cannot keep a script inside its own database, so the {command} is refused")]
    public static partial IGenericMessage ScriptsNotLimited(ILogger<T> logger, string dataStore, string command);

    /// <summary>Logs a command run by a caller without the data engineer role.</summary>
    [MessageLogging(EventId = 20983, Level = LogLevel.Error, Message = "The {command} for data store '{dataStore}' is refused: only the {role} role may run it",
        ClientMessage = "The {command} for data store '{dataStore}' is refused: only the {role} role may run it")]
    public static partial IGenericMessage RoleRequired(ILogger<T> logger, string dataStore, string command, string role);

    /// <summary>Logs a command about to run.</summary>
    [MessageLogging(EventId = 11006, Level = LogLevel.Debug, Message = "Running the {command} on data store '{dataStore}'")]
    public static partial IGenericMessage Running(ILogger<T> logger, string command, string dataStore);

    /// <summary>Logs a command that ran.</summary>
    [MessageLogging(EventId = 11007, Level = LogLevel.Debug, Message = "The {command} on data store '{dataStore}' completed in {elapsedMs}ms")]
    public static partial IGenericMessage Completed(ILogger<T> logger, string command, string dataStore, double elapsedMs);

    /// <summary>Logs a command that failed.</summary>
    [MessageLogging(EventId = 20986, Level = LogLevel.Error, Message = "The {command} on data store '{dataStore}' failed: {reason}", ClientMessage = "The {command} on data store '{dataStore}' failed")]
    public static partial IGenericMessage Failed(ILogger<T> logger, string command, string dataStore, string? reason);

    /// <summary>Logs a data store that cannot be resolved to a connection.</summary>
    [MessageLogging(EventId = 20987, Level = LogLevel.Error, Message = "Data store '{dataStore}' cannot be used: {reason}",
        ClientMessage = "Data store '{dataStore}' cannot be used: {reason}")]
    public static partial IGenericMessage StoreNotResolved(ILogger<T> logger, string dataStore, string reason);

    /// <summary>Logs a maintenance command for a store whose connection cannot be maintained on this host.</summary>
    [MessageLogging(EventId = 20989, Level = LogLevel.Error, Message = "Data store '{dataStore}' cannot be maintained on this host: its connection takes no maintenance commands here, so the {command} is refused",
        ClientMessage = "Data store '{dataStore}' cannot be maintained on this host: its connection takes no maintenance commands here, so the {command} is refused")]
    public static partial IGenericMessage MaintenanceNotSupported(ILogger<T> logger, string dataStore, string command);

    /// <summary>Logs a maintenance command for a store the host declares, run by a caller outside the global tenant.</summary>
    [MessageLogging(EventId = 101415, Level = LogLevel.Error, Message = "The {command} is refused: {reason}",
        ClientMessage = "The {command} is refused: {reason}")]
    public static partial IGenericMessage GlobalTenantRequired(ILogger<T> logger, string command, string reason);

    /// <summary>Logs a command refused because the host's declaration of its data stores could not be read.</summary>
    [MessageLogging(EventId = 70988, Level = LogLevel.Error, Message = "The {command} for data store '{dataStore}' is refused: whether the host declares the store could not be read ({reason})",
        ClientMessage = "The {command} for data store '{dataStore}' is refused: whether the host declares the store could not be read")]
    public static partial IGenericMessage StoreLookupFailed(ILogger<T> logger, string dataStore, string command, string? reason);
}
