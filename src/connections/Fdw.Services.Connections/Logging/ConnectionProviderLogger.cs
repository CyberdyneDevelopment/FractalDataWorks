using System;
using Microsoft.Extensions.Logging;
using Fdw.Messages;
using Fdw.MessageLogging;

namespace Fdw.Services.Connections.Logging;

/// <summary>
/// Static logger class for connection provider operations.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("CONNECTIONS")]
public static partial class ConnectionProviderLogger<T>
{
    /// <summary>
    /// Logs when getting a connection for a specific type.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="connectionType">The type of connection being requested.</param>
    /// <returns>A generic message containing the log information.</returns>
    [MessageLogging(
        EventId = 11003,
        Level = LogLevel.Debug,
        Message = "Getting connection for type: {connectionType}")]
    public static partial IGenericMessage GettingConnection(
        ILogger<T> logger,
        string connectionType);

    /// <summary>
    /// Logs when an unknown connection type is encountered.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="connectionType">The unknown connection type.</param>
    /// <returns>A generic message containing the warning information.</returns>
    [MessageLogging(
        EventId = 61002,
        Level = LogLevel.Warning,
        Message = "Unknown connection type: {connectionType}")]
    public static partial IGenericMessage UnknownConnectionType(
        ILogger<T> logger,
        string connectionType);

    /// <summary>
    /// Logs when no factory is registered for a connection type.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="connectionType">The connection type with no factory.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 61003,
        Level = LogLevel.Error,
        Message = "No factory registered for connection type: {connectionType}")]
    public static partial IGenericMessage NoFactoryRegistered(
        ILogger<T> logger,
        string connectionType);

    /// <summary>
    /// Logs when a connection is successfully created.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="connectionType">The type of connection that was created.</param>
    /// <returns>A generic message containing the log information.</returns>
    [MessageLogging(
        EventId = 11004,
        Level = LogLevel.Debug,
        Message = "Successfully created connection for type: {connectionType}")]
    public static partial IGenericMessage ConnectionCreated(
        ILogger<T> logger,
        string connectionType);

    /// <summary>
    /// Logs when connection creation fails.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="connectionType">The connection type that failed to create.</param>
    /// <param name="error">The error message.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 71001,
        Level = LogLevel.Error,
        Message = "Failed to create connection for type: {connectionType}. Error: {error}")]
    public static partial IGenericMessage ConnectionCreationFailed(
        ILogger<T> logger,
        string connectionType,
        string error);

    /// <summary>
    /// Logs when connection creation throws an exception.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="exception">The exception that occurred.</param>
    /// <param name="connectionType">The connection type that failed to create.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 71002,
        Level = LogLevel.Error,
        Message = "Failed to create connection for type {connectionType}")]
    public static partial IGenericMessage ConnectionCreationException(
        ILogger<T> logger,
        Exception exception,
        string connectionType);

    /// <summary>
    /// Logs when getting a connection by name.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="connectionName">The name of the connection being requested.</param>
    /// <returns>A generic message containing the log information.</returns>
    [MessageLogging(
        EventId = 11005,
        Level = LogLevel.Debug,
        Message = "Getting connection by name: {connectionName}")]
    public static partial IGenericMessage GettingConnectionByName(
        ILogger<T> logger,
        string connectionName);

    /// <summary>
    /// Logs when connection configuration is not found.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="connectionName">The name of the connection configuration that was not found.</param>
    /// <returns>A generic message containing the warning information.</returns>
    [MessageLogging(
        EventId = 31000,
        Level = LogLevel.Error,
        Message = "Connection configuration not found: {connectionName}")]
    public static partial IGenericMessage ConnectionConfigurationNotFound(
        ILogger<T> logger,
        string connectionName);

    /// <summary>
    /// Logs when GetConnection by ID is not implemented.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="configurationId">The configuration ID that was requested.</param>
    /// <returns>A generic message containing the warning information.</returns>
    [MessageLogging(
        EventId = 91000,
        Level = LogLevel.Warning,
        Message = "GetConnection by ID is not implemented: {configurationId}")]
    public static partial IGenericMessage GetConnectionByIdNotImplemented(
        ILogger<T> logger,
        int configurationId);

    /// <summary>
    /// Logs when getting a connection by configuration name.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="configurationName">The name of the configuration being used.</param>
    /// <returns>A generic message containing the log information.</returns>
    [MessageLogging(
        EventId = 11006,
        Level = LogLevel.Debug,
        Message = "Getting connection by configuration name: {configurationName}")]
    public static partial IGenericMessage GettingConnectionByConfigurationName(
        ILogger<T> logger,
        string configurationName);

    /// <summary>
    /// Logs when configuration section is not found.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="configurationName">The name of the configuration section that was not found.</param>
    /// <returns>A generic message containing the warning information.</returns>
    [MessageLogging(
        EventId = 31001,
        Level = LogLevel.Warning,
        Message = "Configuration section not found: Connections:{configurationName}")]
    public static partial IGenericMessage ConfigurationSectionNotFound(
        ILogger<T> logger,
        string configurationName);

    /// <summary>
    /// Logs when ConnectionType is not specified in configuration.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="configurationName">The name of the configuration with missing ConnectionType.</param>
    /// <returns>A generic message containing the warning information.</returns>
    [MessageLogging(
        EventId = 61004,
        Level = LogLevel.Warning,
        Message = "ConnectionType not specified in configuration section: {configurationName}")]
    public static partial IGenericMessage ConnectionTypeNotSpecified(
        ILogger<T> logger,
        string configurationName);

    /// <summary>
    /// Logs when unknown connection type is found in configuration.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="connectionType">The unknown connection type from configuration.</param>
    /// <returns>A generic message containing the warning information.</returns>
    [MessageLogging(
        EventId = 61005,
        Level = LogLevel.Warning,
        Message = "Unknown connection type in configuration: {connectionType}")]
    public static partial IGenericMessage UnknownConnectionTypeInConfiguration(
        ILogger<T> logger,
        string connectionType);

    /// <summary>
    /// Logs when configuration binding fails.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="configurationType">The type that configuration failed to bind to.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 91001,
        Level = LogLevel.Error,
        Message = "Failed to bind configuration section to type: {configurationType}")]
    public static partial IGenericMessage ConfigurationBindingFailed(
        ILogger<T> logger,
        string? configurationType);

    /// <summary>
    /// Logs when getting connection by configuration name fails with exception.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="exception">The exception that occurred.</param>
    /// <param name="configurationName">The configuration name that failed.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 71003,
        Level = LogLevel.Error,
        Message = "Failed to get connection by configuration name: {configurationName}")]
    public static partial IGenericMessage GetConnectionByNameException(
        ILogger<T> logger,
        Exception exception,
        string configurationName);

    /// <summary>
    /// Logs when attempting to get a typed connection.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="targetType">The target type being requested.</param>
    /// <returns>A generic message containing the log information.</returns>
    [MessageLogging(
        EventId = 11007,
        Level = LogLevel.Debug,
        Message = "Attempting to get connection as type: {targetType}")]
    public static partial IGenericMessage AttemptingTypedConnection(
        ILogger<T> logger,
        string targetType);

    /// <summary>
    /// Logs when connection cast to specific type succeeds.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="targetType">The target type that was successfully cast to.</param>
    /// <returns>A generic message containing the log information.</returns>
    [MessageLogging(
        EventId = 11008,
        Level = LogLevel.Debug,
        Message = "Successfully cast connection to type: {targetType}")]
    public static partial IGenericMessage ConnectionCastSucceeded(
        ILogger<T> logger,
        string targetType);

    /// <summary>
    /// Logs when connection cast to specific type fails.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="targetType">The target type that failed to cast to.</param>
    /// <param name="actualType">The actual type of the connection.</param>
    /// <returns>A generic message containing the warning information.</returns>
    [MessageLogging(
        EventId = 91002,
        Level = LogLevel.Warning,
        Message = "Failed to cast connection to type: {targetType}. Actual type: {actualType}")]
    public static partial IGenericMessage ConnectionCastFailed(
        ILogger<T> logger,
        string targetType,
        string actualType);

    /// <summary>
    /// Logs when getting a data connection by name.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="connectionName">The name of the data connection being requested.</param>
    /// <returns>A generic message containing the log information.</returns>
    [MessageLogging(
        EventId = 11009,
        Level = LogLevel.Debug,
        Message = "Getting data connection by name: {connectionName}")]
    public static partial IGenericMessage GettingDataConnection(
        ILogger<T> logger,
        string connectionName);

    /// <summary>
    /// Logs when a connection does not support IDataConnection.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="connectionName">The name of the connection.</param>
    /// <param name="actualType">The actual type of the connection.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 41000,
        Level = LogLevel.Error,
        Message = "Connection '{connectionName}' does not implement IDataConnection. Actual type: {actualType}")]
    public static partial IGenericMessage ConnectionNotDataConnection(
        ILogger<T> logger,
        string connectionName,
        string actualType);

    /// <summary>
    /// Logs when starting to load connection configurations from appsettings.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <returns>A generic message containing the log information.</returns>
    [MessageLogging(
        EventId = 11010,
        Level = LogLevel.Debug,
        Message = "Loading connection configurations from Connections section")]
    public static partial IGenericMessage LoadingConnectionConfigurations(ILogger<T> logger);

    /// <summary>
    /// Logs when a connection configuration is successfully loaded.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="connectionName">The name of the connection.</param>
    /// <param name="connectionType">The type of connection.</param>
    /// <returns>A generic message containing the log information.</returns>
    [MessageLogging(
        EventId = 11011,
        Level = LogLevel.Information,
        Message = "Loaded connection configuration '{connectionName}' (type: {connectionType})")]
    public static partial IGenericMessage ConnectionConfigurationLoaded(
        ILogger<T> logger,
        string connectionName,
        string connectionType);

    /// <summary>
    /// Logs when all connection configurations have been loaded.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="count">The number of configurations loaded.</param>
    /// <returns>A generic message containing the log information.</returns>
    [MessageLogging(
        EventId = 11012,
        Level = LogLevel.Information,
        Message = "Loaded {count} connection configuration(s)")]
    public static partial IGenericMessage ConnectionConfigurationsLoaded(
        ILogger<T> logger,
        int count);

    /// <summary>
    /// Logs when connection is successfully retrieved from cache.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="connectionName">The name of the connection.</param>
    /// <returns>A generic message containing the log information.</returns>
    [MessageLogging(
        EventId = 11013,
        Level = LogLevel.Debug,
        Message = "Retrieved connection configuration '{connectionName}' from cache")]
    public static partial IGenericMessage ConnectionConfigurationRetrievedFromCache(
        ILogger<T> logger,
        string connectionName);

    /// <summary>
    /// Logs when creating a connection using factory.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="connectionName">The name of the connection.</param>
    /// <param name="factoryType">The factory type being used.</param>
    /// <returns>A generic message containing the log information.</returns>
    [MessageLogging(
        EventId = 11014,
        Level = LogLevel.Debug,
        Message = "Creating connection '{connectionName}' using factory {factoryType}")]
    public static partial IGenericMessage CreatingConnectionWithFactory(
        ILogger<T> logger,
        string connectionName,
        string factoryType);

    /// <summary>
    /// Logs when the Connections section is not found in configuration.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <returns>A generic message containing the warning information.</returns>
    [MessageLogging(
        EventId = 31002,
        Level = LogLevel.Warning,
        Message = "Connections section not found in configuration")]
    public static partial IGenericMessage ConnectionsSectionNotFound(ILogger<T> logger);

    /// <summary>
    /// Logs when a connection factory is not registered in DI.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="connectionName">The name of the connection.</param>
    /// <param name="factoryType">The factory type that was not found.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 61006,
        Level = LogLevel.Error,
        Message = "Factory for connection '{connectionName}' not registered in DI. Expected type: {factoryType}")]
    public static partial IGenericMessage FactoryNotRegisteredInDi(
        ILogger<T> logger,
        string connectionName,
        string factoryType);

    /// <summary>
    /// Logs when the provider subscribes to configuration change notifications.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    [MessageLogging(
        EventId = 11021,
        Level = LogLevel.Debug,
        Message = "Subscribed to connection configuration change notifications")]
    public static partial IGenericMessage SubscribedToConfigurationChanges(ILogger<T> logger);

    /// <summary>
    /// Logs when configuration changes are detected.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    [MessageLogging(
        EventId = 11022,
        Level = LogLevel.Information,
        Message = "Connection configuration changed, clearing cache")]
    public static partial IGenericMessage ConfigurationChanged(ILogger<T> logger);

    /// <summary>
    /// Logs when the connection cache is cleared.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="count">The number of cache entries cleared.</param>
    [MessageLogging(
        EventId = 11023,
        Level = LogLevel.Debug,
        Message = "Cleared {count} cached connection configuration(s)")]
    public static partial IGenericMessage CacheCleared(ILogger<T> logger, int count);

    /// <summary>
    /// Logs when configuration loading fails.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="connectionName">The connection name that failed to load.</param>
    /// <param name="typeName">The type name of the configuration.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 71004,
        Level = LogLevel.Error,
        Message = "Failed to load configuration '{connectionName}' for type '{typeName}'")]
    public static partial IGenericMessage ConfigurationLoadFailed(
        ILogger<T> logger,
        string connectionName,
        string typeName);

    /// <summary>
    /// Logs when factory creation fails with the underlying reason.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="connectionName">The connection name.</param>
    /// <param name="factoryType">The factory type that was used.</param>
    /// <param name="reason">The underlying reason for failure.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 71005,
        Level = LogLevel.Error,
        Message = "Factory '{factoryType}' failed to create connection '{connectionName}': {reason}")]
    public static partial IGenericMessage FactoryCreationFailed(
        ILogger<T> logger,
        string connectionName,
        string factoryType,
        string reason);

    /// <summary>
    /// Logs when a connection is successfully created.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="connectionName">The connection name.</param>
    /// <param name="connectionType">The type of connection created.</param>
    [MessageLogging(
        EventId = 11024,
        Level = LogLevel.Information,
        Message = "Connection '{connectionName}' created successfully (type: {connectionType})")]
    public static partial IGenericMessage ConnectionCreatedSuccessfully(
        ILogger<T> logger,
        string connectionName,
        string connectionType);

    // ═══════════════════════════════════════════════════════════════════════════
    // Trace-Level Diagnostic Events
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Traces when starting to resolve a connection factory.
    /// </summary>
    [MessageLogging(
        EventId = 11025,
        Level = LogLevel.Trace,
        Message = "Resolving factory for connection type '{connectionType}'")]
    public static partial IGenericMessage ResolvingFactory(
        ILogger<T> logger,
        string connectionType);

    /// <summary>
    /// Traces when factory resolution succeeds.
    /// </summary>
    [MessageLogging(
        EventId = 11026,
        Level = LogLevel.Trace,
        Message = "Factory resolved for connection type '{connectionType}': {factoryType}")]
    public static partial IGenericMessage FactoryResolved(
        ILogger<T> logger,
        string connectionType,
        string factoryType);

    /// <summary>
    /// Traces when looking up configuration by name.
    /// </summary>
    [MessageLogging(
        EventId = 11027,
        Level = LogLevel.Trace,
        Message = "Looking up configuration for connection '{connectionName}'")]
    public static partial IGenericMessage LookingUpConfiguration(
        ILogger<T> logger,
        string connectionName);

    /// <summary>
    /// Traces when configuration is found.
    /// </summary>
    [MessageLogging(
        EventId = 11028,
        Level = LogLevel.Trace,
        Message = "Configuration found for connection '{connectionName}': Type='{connectionType}'")]
    public static partial IGenericMessage ConfigurationFound(
        ILogger<T> logger,
        string connectionName,
        string connectionType);

    /// <summary>
    /// Traces available connections in provider.
    /// </summary>
    [MessageLogging(
        EventId = 11029,
        Level = LogLevel.Trace,
        Message = "Available connections: [{connectionNames}]")]
    public static partial IGenericMessage AvailableConnections(
        ILogger<T> logger,
        string connectionNames);

    /// <summary>
    /// Traces when starting factory registration with provider.
    /// </summary>
    [MessageLogging(
        EventId = 11030,
        Level = LogLevel.Trace,
        Message = "Registering factory '{factoryType}' for connection type '{connectionType}'")]
    public static partial IGenericMessage RegisteringFactory(
        ILogger<T> logger,
        string factoryType,
        string connectionType);

    /// <summary>
    /// Traces when configuration provider is registered.
    /// </summary>
    [MessageLogging(
        EventId = 11031,
        Level = LogLevel.Trace,
        Message = "Registering configuration provider for connection type '{connectionType}'")]
    public static partial IGenericMessage RegisteringConfigurationProvider(
        ILogger<T> logger,
        string connectionType);

    /// <summary>
    /// Traces when connection factory Create method is called.
    /// </summary>
    [MessageLogging(
        EventId = 11032,
        Level = LogLevel.Trace,
        Message = "Factory.Create called for connection '{connectionName}' (type: {connectionType})")]
    public static partial IGenericMessage FactoryCreateCalled(
        ILogger<T> logger,
        string connectionName,
        string connectionType);

    /// <summary>
    /// Traces when connection pool is accessed.
    /// </summary>
    [MessageLogging(
        EventId = 11033,
        Level = LogLevel.Trace,
        Message = "Accessing connection pool for '{connectionName}'")]
    public static partial IGenericMessage AccessingConnectionPool(
        ILogger<T> logger,
        string connectionName);

    /// <summary>
    /// Traces IOptionsMonitor configuration count.
    /// </summary>
    [MessageLogging(
        EventId = 11034,
        Level = LogLevel.Trace,
        Message = "IOptionsMonitor contains {count} connection configuration(s)")]
    public static partial IGenericMessage OptionsMonitorCount(
        ILogger<T> logger,
        int count);

    /// <summary>
    /// Traces when iterating over configuration providers.
    /// </summary>
    [MessageLogging(
        EventId = 11035,
        Level = LogLevel.Trace,
        Message = "Searching {count} configuration provider(s) for connection '{connectionName}'")]
    public static partial IGenericMessage SearchingConfigurationProviders(
        ILogger<T> logger,
        int count,
        string connectionName);

    /// <summary>
    /// Traces when connection configuration binding starts.
    /// </summary>
    [MessageLogging(
        EventId = 11036,
        Level = LogLevel.Trace,
        Message = "Binding configuration section '{sectionName}' for connection type '{connectionType}'")]
    public static partial IGenericMessage BindingConfigurationSection(
        ILogger<T> logger,
        string sectionName,
        string connectionType);

    // ═══════════════════════════════════════════════════════════════════════════
    // Connection Instance Cache Events
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Traces when a connection is retrieved from the instance cache.
    /// </summary>

    /// <summary>
    /// Logs when a connection is not found in cache and will be created.
    /// </summary>

    /// <summary>
    /// Logs when the connection instance cache is invalidated due to configuration change.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="entriesCleared">The number of cache entries that were cleared.</param>
    /// <returns>A generic message containing the log information.</returns>
    [MessageLogging(
        EventId = 11015,
        Level = LogLevel.Information,
        Message = "Connection instance cache invalidated, cleared {entriesCleared} cached connection(s)")]
    public static partial IGenericMessage ConnectionCacheInvalidated(
        ILogger<T> logger,
        int entriesCleared);

    /// <summary>
    /// Logs when a single cached connection entry is evicted and disposed.
    /// </summary>

    /// <summary>
    /// Logs when disposing a cached connection fails.
    /// </summary>

    /// <summary>
    /// Logs when a stale connection is evicted from the cache.
    /// </summary>

    /// <summary>
    /// Logs when parent provider registration fails.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="error">The error message from the failed result.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 61007,
        Level = LogLevel.Error,
        Message = "Failed to register parent configuration provider: {error}")]
    public static partial IGenericMessage DomainConfigurationProviderRegistrationFailed(
        ILogger<T> logger,
        string error);

    // ═══════════════════════════════════════════════════════════════════════════
    // Composed-Header Factory Path Events

    /// <summary>Logs when a connection header has no Configuration after PopulateTypedBody.</summary>
    [MessageLogging(
        EventId = 61009,
        Level = LogLevel.Warning,
        Message = "Connection header '{connectionName}' (type '{implementation}') has no typed body configuration — cannot create connection")]
    public static partial IGenericMessage ComposedHeaderNoConfiguration(
        ILogger<T> logger,
        string connectionName,
        string implementation);

    /// <summary>Logs when no factory is registered for the service option type on the composed-header path.</summary>
    [MessageLogging(
        EventId = 61010,
        Level = LogLevel.Error,
        Message = "No factory registered for service option type '{implementation}' (connection '{connectionName}') on composed-header path")]
    public static partial IGenericMessage ComposedHeaderNoFactory(
        ILogger<T> logger,
        string implementation,
        string connectionName);

    /// <summary>Traces the composed-header factory.Create call.</summary>
    [MessageLogging(
        EventId = 11037,
        Level = LogLevel.Trace,
        Message = "Creating connection '{connectionName}' via composed-header factory (type '{implementation}', body '{bodyType}')")]
    public static partial IGenericMessage ComposedHeaderCreating(
        ILogger<T> logger,
        string connectionName,
        string implementation,
        string bodyType);

    /// <summary>Traces successful connection creation on the composed-header path.</summary>
    [MessageLogging(
        EventId = 11038,
        Level = LogLevel.Trace,
        Message = "Connection '{connectionName}' created from composed header (type '{implementation}')")]
    public static partial IGenericMessage ComposedHeaderCreated(
        ILogger<T> logger,
        string connectionName,
        string implementation);

    /// <summary>
    /// Logs when the provider subscribes to system (ctrl) configuration change notifications.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    [MessageLogging(
        EventId = 11039,
        Level = LogLevel.Debug,
        Message = "Subscribed to system connection configuration change notifications")]
    public static partial IGenericMessage SubscribedToSystemConfigurationChanges(ILogger<T> logger);

    /// <summary>
    /// Logs when a connection header carries no Implementation, so there is nothing to dispatch on.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="connectionName">The connection being resolved.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 71006,
        Level = LogLevel.Error,
        Message = "Cannot resolve connection '{connectionName}' — its configuration header declares no Implementation, so no connection kind can be selected")]
    public static partial IGenericMessage ImplementationMissing(
        ILogger<T> logger,
        string connectionName);

    /// <summary>
    /// Logs when a connection header has a Implementation but no typed body was composed onto it.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="connectionName">The connection being resolved.</param>
    /// <param name="implementation">The connection's Implementation.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 71011,
        Level = LogLevel.Error,
        Message = "Cannot resolve connection '{connectionName}' — its '{implementation}' typed body is missing from the composed header")]
    public static partial IGenericMessage TypedBodyMissing(
        ILogger<T> logger,
        string connectionName,
        string implementation);

    /// <summary>
    /// Logs when the factory registered for a connection's Implementation does not implement
    /// <see cref="Fdw.Services.Connections.Abstractions.IConnectionFactory"/>, so it cannot receive
    /// the FDW secret-manager provider.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="connectionName">The connection being resolved.</param>
    /// <param name="implementation">The connection's Implementation.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 71007,
        Level = LogLevel.Error,
        Message = "Cannot resolve connection '{connectionName}' — factory for '{implementation}' does not implement IConnectionFactory")]
    public static partial IGenericMessage FactoryNotConnectionFactory(
        ILogger<T> logger,
        string connectionName,
        string implementation);

    /// <summary>
    /// Logs when a connection is requested before the header configuration provider has been wired
    /// (phase 3 of the domain's three-phase registration has not run yet).
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="identifier">The name or id being resolved.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 71008,
        Level = LogLevel.Error,
        Message = "Cannot resolve connection '{identifier}' — no header configuration provider registered (RegisterDomainConfigurationProvider has not run)")]
    public static partial IGenericMessage DomainConfigurationProviderNotRegistered(
        ILogger<T> logger,
        string identifier);

    /// <summary>
    /// Logs when a caller supplies a connection configuration with no Name. The connection cache is
    /// name-keyed, so a nameless configuration cannot be resolved or shared.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="connectionId">The configuration's Id.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 71009,
        Level = LogLevel.Error,
        Message = "Connection configuration (Id: {connectionId}) has no Name — cannot resolve a connection from it")]
    public static partial IGenericMessage ConnectionConfigurationNameMissing(
        ILogger<T> logger,
        string connectionId);

    /// <summary>
    /// Logs when a freshly created connection reports itself stale immediately after the stale cache
    /// entry was evicted and rebuilt — a factory or configuration defect, not a cache problem.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="connectionName">The connection being resolved.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 71010,
        Level = LogLevel.Error,
        Message = "Connection '{connectionName}' is stale immediately after creation — the factory or its configuration is producing unusable connections")]
    public static partial IGenericMessage ConnectionStaleOnCreation(
        ILogger<T> logger,
        string connectionName);

    /// <summary>
    /// Logs the start of the domain configuration cascade. Trace: the finest grain — it fires once
    /// per option that calls the cascade, and the cascade is idempotent, so repeats are expected
    /// and are themselves the evidence that every option is calling it.
    /// </summary>
    [MessageLogging(
        EventId = 11016,
        Level = LogLevel.Trace,
        Message = "{providerType}: registering domain configuration (header provider, typed-config abstractions, health checkable, health service)")]
    public static partial IGenericMessage DomainConfigurationRegistering(
        ILogger<T> logger,
        string providerType);

    /// <summary>
    /// Logs completion of the domain configuration cascade. Debug: one line summarising what the
    /// Trace above announced, so a reader at Debug sees the step happened without the per-call noise.
    /// </summary>
    [MessageLogging(
        EventId = 11017,
        Level = LogLevel.Debug,
        Message = "{providerType}: domain configuration registered (idempotent — first caller wins)")]
    public static partial IGenericMessage DomainConfigurationRegistered(
        ILogger<T> logger,
        string providerType);
}
