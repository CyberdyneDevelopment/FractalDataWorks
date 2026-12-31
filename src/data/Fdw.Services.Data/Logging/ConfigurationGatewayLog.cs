using Microsoft.Extensions.Logging;
using Fdw.Messages;
using Fdw.MessageLogging;

namespace Fdw.Services.Data.Logging;

/// <summary>
/// MessageLogging for ConfigurationGateway operations.
/// EventId range: 1050-1059
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATA")]
public static partial class ConfigurationGatewayLog<T>
{
    /// <summary>Logged when the gateway initialises and binds its connection.</summary>
    [MessageLogging(EventId = 11013, Level = LogLevel.Debug,
        Message = "ConfigurationGateway initialised with connection '{connectionName}'")]
    public static partial IGenericMessage Initialised(ILogger<T> logger, string connectionName);

    /// <summary>Logged when the configured connection name is not found in IDataConnectionProvider.</summary>
    [MessageLogging(EventId = 31004, Level = LogLevel.Error,
        Message = "ConfigurationGateway: connection '{connectionName}' not found in IDataConnectionProvider")]
    public static partial IGenericMessage ConnectionNotFound(ILogger<T> logger, string connectionName);

    /// <summary>Logged when the generation of a configuration database could not be read.</summary>
    [MessageLogging(EventId = 71004, Level = LogLevel.Warning,
        Message = "ConfigurationGateway: the generation of the database behind connection '{connectionName}' could not be read: {reason}")]
    public static partial IGenericMessage GenerationNotRead(ILogger<T> logger, string connectionName, string reason);

    /// <summary>Logged when the connection factory fails to create a connection.</summary>
    [MessageLogging(EventId = 71001, Level = LogLevel.Error,
        Message = "ConfigurationGateway: failed to create connection '{connectionName}': {reason}")]
    public static partial IGenericMessage ConnectionCreationFailed(ILogger<T> logger, string connectionName, string reason);

    /// <summary>Logged when a command's target states a container and no data store (FDW-10131): a fault of the code that built the target.</summary>
    [MessageLogging(EventId = 91995, Level = LogLevel.Error,
        Message = "ConfigurationGateway: the target of container '{container}' states no data store")]
    public static partial IGenericMessage TargetWithoutDataStore(ILogger<T> logger, string container);

    /// <summary>Logged when a container a command reads is not declared in the configuration schema (FDW-10131).</summary>
    [MessageLogging(EventId = 61963, Level = LogLevel.Error,
        Message = "ConfigurationGateway: container '{container}' is not declared in data store '{dataStore}' of the configuration schema")]
    public static partial IGenericMessage ContainerNotDeclared(ILogger<T> logger, string container, string dataStore);

    /// <summary>A transaction was asked for on a connection that is not this gateway's.</summary>
    [MessageLogging(EventId = 41007, Level = LogLevel.Error,
        Message = "The configuration gateway of connection '{connectionName}' cannot open a transaction on '{requestedName}': it opens transactions on its own connection only")]
    public static partial IGenericMessage TransactionOnAnotherConnection(ILogger<T> logger, string connectionName, string requestedName);

    /// <summary>Logged when Execute throws an unhandled exception.</summary>
    [MessageLogging(EventId = 91571, Level = LogLevel.Error,
        Message = "ConfigurationGateway.Execute threw an exception for container '{container}'")]
    public static partial IGenericMessage ExecuteException(ILogger<T> logger, Exception ex, string container);

    // =========================================================================
    // Schema-binding MessageLogging (EventId range: 5585-5599)
    // Allocated within the 5500-5599 Services.Data domain range.
    // =========================================================================

    /// <summary>Logged when the bound ConfigurationSchema contains no DataStores.</summary>
    [MessageLogging(EventId = 61001, Level = LogLevel.Error,
        Message = "ConfigurationGateway: ConfigurationSchema is bound but contains no DataStores — tree will be empty and container resolution will fail")]
    public static partial IGenericMessage SchemaEmpty(ILogger<T> logger);

    /// <summary>Logged after the IDataStore tree is successfully built from the bound ConfigurationSchema.</summary>
    [MessageLogging(EventId = 11014, Level = LogLevel.Information,
        Message = "ConfigurationGateway: IDataStore tree built from ConfigurationSchema — {storeCount} store(s), {containerCount} container(s)")]
    public static partial IGenericMessage TreeBuiltFromSchema(ILogger<T> logger, int storeCount, int containerCount);

    /// <summary>
    /// Logged when a caller attempts to execute a DataSetTarget through ConfigurationGateway,
    /// which has no DataSet federation layer.
    /// </summary>
    /// <remarks>
    /// Why: ConfigurationGateway is a single-connection gateway to ConfigurationDb. DataSet
    /// federation (multi-source, cross-connection joins) is exclusively a DataGatewayService concern.
    /// Routing a DataSetTarget here is always a caller bug — fail loud rather than silently return empty.
    /// </remarks>
    [MessageLogging(EventId = 61004, Level = LogLevel.Error,
        Message = "ConfigurationGateway does not support DataSetTarget '{dataSetName}' — DataSet execution requires DataGatewayService")]
    public static partial IGenericMessage DataSetTargetNotSupported(ILogger<T> logger, string dataSetName);

    /// <summary>
    /// Logged when container resolution is asked for an empty container name and returns null.
    /// </summary>
    /// <remarks>
    /// Why Error, not Debug (FDW-583): the operation cannot complete — Execute turns this into a
    /// structured Failure result, and the printed record must name the reason instead of staying
    /// silent below the default print threshold.
    /// </remarks>
    [MessageLogging(EventId = 21802, Level = LogLevel.Error,
        Message = "ConfigurationGateway.ResolveContainer: returning null — Container is empty",
        ClientMessage = "ConfigurationGateway.ResolveContainer: returning null — Container is empty")]
    public static partial IGenericMessage ResolveContainerEmpty(ILogger<T> logger);

    /// <summary>
    /// Logged when container resolution cannot find the named store in the built tree and returns null.
    /// </summary>
    /// <remarks>
    /// Why Error, not Debug (FDW-583): same reasoning as <see cref="ResolveContainerEmpty"/> — this is
    /// a terminal, addressed lookup (the caller named the store), not a probe-loop miss, so a failure
    /// here is the final answer for the request and must print.
    /// </remarks>
    [MessageLogging(EventId = 31575, Level = LogLevel.Error,
        Message = "ConfigurationGateway.ResolveContainer: store '{dataStoreName}' not found in tree of {count} store(s): [{available}]", ClientMessage = "Data store '{dataStoreName}' was not found.")]
    public static partial IGenericMessage ResolveContainerStoreNotFound(ILogger<T> logger, string dataStoreName, int count, string available);

    /// <summary>
    /// Logged when container resolution scanned every path in the resolved store (target.Path was
    /// empty) and none contained the named container.
    /// </summary>
    [MessageLogging(EventId = 31576, Level = LogLevel.Error,
        Message = "ConfigurationGateway.ResolveContainer: container '{containerName}' not found in any path of DataStore '{dataStoreName}'", ClientMessage = "Container '{containerName}' was not found in data store '{dataStoreName}'.")]
    public static partial IGenericMessage ResolveContainerNotFoundInAnyPath(ILogger<T> logger, string containerName, string dataStoreName);

    /// <summary>
    /// Logs that a container was named with no path and two or more paths of the data store hold one of that name (FDW-8880).
    /// </summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="containerName">The container name given.</param>
    /// <param name="dataStoreName">The data store.</param>
    /// <param name="paths">The paths that hold a container of that name, comma separated.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> the refusal carries.</returns>
    [MessageLogging(EventId = 21470, Level = LogLevel.Error,
        Message = "ConfigurationGateway.ResolveContainer: container '{containerName}' is held in the paths [{paths}] of DataStore '{dataStoreName}'; state the path")]
    public static partial IGenericMessage ResolveContainerInSeveralPaths(ILogger<T> logger, string containerName, string dataStoreName, string paths);

    /// <summary>Traces entry into ConfigurationGateway.Execute with the target address.</summary>
    [MessageLogging(EventId = 11017, Level = LogLevel.Trace,
        Message = "ConfigurationGateway.Execute entry: store='{dataStore}', path='{path}', container='{container}'")]
    public static partial IGenericMessage ExecuteEntry(ILogger<T> logger, string dataStore, string? path, string container);

    /// <summary>Traces exit from ConfigurationGateway.Execute with the outcome.</summary>
    [MessageLogging(EventId = 11018, Level = LogLevel.Trace,
        Message = "ConfigurationGateway.Execute exit: container='{container}', success={success}")]
    public static partial IGenericMessage ExecuteExit(ILogger<T> logger, string container, bool success);

    /// <summary>Traces entry into ConfigurationGateway.BuildConnection.</summary>
    [MessageLogging(EventId = 11019, Level = LogLevel.Trace,
        Message = "ConfigurationGateway.BuildConnection entry: resolving connection '{connectionName}'")]
    public static partial IGenericMessage BuildConnectionEntry(ILogger<T> logger, string connectionName);

    /// <summary>Traces exit from ConfigurationGateway.BuildConnection with the outcome.</summary>
    [MessageLogging(EventId = 11020, Level = LogLevel.Trace,
        Message = "ConfigurationGateway.BuildConnection exit: connection '{connectionName}', success={success}")]
    public static partial IGenericMessage BuildConnectionExit(ILogger<T> logger, string connectionName, bool success);

    /// <summary>Logged when the gateway is registered, naming the connection type it will use.</summary>
    [MessageLogging(EventId = 11968, Level = LogLevel.Information,
        Message = "ConfigurationGateway registered using connection type '{connectionType}' from '{schemaFile}'. "
                + "To use a different type, set Implementation on the connection in that file and reference the "
                + "package that provides it (e.g. ReferenceConnections.MsSql.ServiceType for 'MsSql'). "
                + "Registered types: {registeredTypes}")]
    public static partial IGenericMessage RegisteredWithConnectionType(
        ILogger<T> logger, string connectionType, string schemaFile, string registeredTypes);

    /// <summary>Logged when the schema names a connection type that is not registered in ConnectionTypes.</summary>
    [MessageLogging(EventId = 71766, Level = LogLevel.Error,
        Message = "ConfigurationGateway: connection type '{connectionType}' declared in '{schemaFile}' is not "
                + "registered. Is the package that provides it referenced? A [Implementation] registers itself "
                + "at assembly load, so an unreferenced package contributes nothing. Registered types: {registeredTypes}")]
    public static partial IGenericMessage ConnectionTypeNotRegistered(
        ILogger<T> logger, string connectionType, string schemaFile, string registeredTypes);
    /// <summary>Explains why a configuration read does not execute SQL.</summary>
    // Why Debug: one line per cache hit is a per-call outcome, not something an operator acts on. A
    // sign-in composes every row of the role, permission and role-permission catalogs with a read
    // each, so at Information this line was 676 of the 741 lines one login and two /users/me wrote
    // (FDW-987). A real miss is still visible: ExecuteEntry/ExecuteExit at Trace, and the
    // connection's own SQL logging.
    [MessageLogging(EventId = 11021, Level = LogLevel.Debug,
        Message = "Configuration cache hit: store='{dataStore}', path='{path}', container='{container}'; SQL execution skipped")]
    public static partial IGenericMessage CachedRead(ILogger<T> logger, string dataStore, string? path, string container);

    /// <summary>Explains why a value built from configuration reads was handed back but not kept.</summary>
    // Why Debug: a per-call outcome of the cache, the same altitude as the cache hit above. 11089 is this package's
    // own slot in the catalog's non-error category (11000 and up), because the message has a meaning of its own;
    // 10001 is the generic Informational and is already held under this prefix by InFlightJoined.
    [MessageLogging(EventId = 11089, Level = LogLevel.Debug,
        Message = "Derived value '{name}' was built and not kept: {reason}")]
    public static partial IGenericMessage DerivedNotKept(ILogger<T> logger, string name, string reason);
}
