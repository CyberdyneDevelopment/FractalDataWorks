using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.Sqlite.Logging;

/// <summary>
/// MessageLogging for SQLite connection operations.
/// EventId range: 11006-11030 for what is only logged. A failure has a number in its result category (FDW-10661): the number divided by 10000.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("SQLITE")]
public static partial class SqliteConnectionLog<T>
{
    // ═══════════════════════════════════════════════════════════════════════════
    // Trace
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Logs when building a SQLite connection string.
    /// </summary>
    [MessageLogging(EventId = 11006, Level = LogLevel.Trace, Message = "Building SQLite connection string for '{connectionName}'")]
    public static partial IGenericMessage BuildingConnectionString(ILogger<T> logger, string connectionName);

    /// <summary>
    /// Logs when resolving a secret manager for password retrieval.
    /// </summary>
    [MessageLogging(EventId = 11007, Level = LogLevel.Trace, Message = "Resolving secret manager '{secretManagerName}' for SQLite connection '{connectionName}'")]
    public static partial IGenericMessage ResolvingSecretManager(ILogger<T> logger, string secretManagerName, string connectionName);

    /// <summary>
    /// Logs when entering the factory Create method.
    /// </summary>
    [MessageLogging(EventId = 11008, Level = LogLevel.Trace, Message = "Entering SqliteConnectionFactory.Create for '{connectionName}'")]
    public static partial IGenericMessage TraceFactoryCreateEntry(ILogger<T> logger, string connectionName);

    /// <summary>
    /// Logs when entering the Execute method.
    /// </summary>
    [MessageLogging(EventId = 11009, Level = LogLevel.Trace, Message = "Entering SqliteConnection.Execute for '{connectionName}'")]
    public static partial IGenericMessage TraceExecuteEntry(ILogger<T> logger, string connectionName);

    // ═══════════════════════════════════════════════════════════════════════════
    // Debug
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Logs resolved SQLite configuration details.
    /// </summary>
    [MessageLogging(EventId = 11010, Level = LogLevel.Debug, Message = "SQLite configuration resolved for '{connectionName}': DataSource={dataSource}, Mode={mode}")]
    public static partial IGenericMessage ConfigurationResolved(ILogger<T> logger, string connectionName, string dataSource, string mode);

    /// <summary>
    /// Logs when a SQLite command is being executed.
    /// </summary>
    [MessageLogging(EventId = 11011, Level = LogLevel.Debug, Message = "Executing SQLite command on '{connectionName}': {commandText} ({parameterCount} params)")]
    public static partial IGenericMessage ExecutingCommand(ILogger<T> logger, string connectionName, string commandText, int parameterCount);

    /// <summary>
    /// Logs when a SQLite command completes.
    /// </summary>
    [MessageLogging(EventId = 11012, Level = LogLevel.Debug, Message = "SQLite command completed on '{connectionName}': {rowsAffected} rows affected")]
    public static partial IGenericMessage CommandCompleted(ILogger<T> logger, string connectionName, int rowsAffected);

    /// <summary>
    /// Logs the start of a transaction.
    /// </summary>
    [MessageLogging(EventId = 11013, Level = LogLevel.Debug, Message = "SQLite transaction begun on '{connectionName}'")]
    public static partial IGenericMessage TransactionBegan(ILogger<T> logger, string connectionName);

    // ═══════════════════════════════════════════════════════════════════════════
    // Information
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Logs when a SQLite connection is successfully opened.
    /// </summary>
    [MessageLogging(EventId = 11014, Level = LogLevel.Information, Message = "SQLite connection opened for '{connectionName}': {dataSource}")]
    public static partial IGenericMessage ConnectionOpened(ILogger<T> logger, string connectionName, string dataSource);

    /// <summary>
    /// Logs when a SQLite connection is closed.
    /// </summary>
    [MessageLogging(EventId = 11015, Level = LogLevel.Information, Message = "SQLite connection closed for '{connectionName}'")]
    public static partial IGenericMessage ConnectionClosed(ILogger<T> logger, string connectionName);

    /// <summary>
    /// Logs when a transaction is committed.
    /// </summary>
    [MessageLogging(EventId = 11016, Level = LogLevel.Information, Message = "SQLite transaction committed on '{connectionName}'")]
    public static partial IGenericMessage TransactionCommitted(ILogger<T> logger, string connectionName);

    // ═══════════════════════════════════════════════════════════════════════════
    // Warning
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Logs when a transaction is rolled back.
    /// </summary>
    [MessageLogging(EventId = 11017, Level = LogLevel.Warning, Message = "SQLite transaction rolled back on '{connectionName}': {reason}")]
    public static partial IGenericMessage TransactionRolledBack(ILogger<T> logger, string connectionName, string reason);

    /// <summary>
    /// Logs when disconnection fails cleanly.
    /// </summary>
    [MessageLogging(EventId = 11018, Level = LogLevel.Warning, Message = "SQLite disconnection failed for '{connectionName}': {errorMessage}")]
    public static partial IGenericMessage DisconnectionFailed(ILogger<T> logger, string connectionName, string errorMessage);

    // ═══════════════════════════════════════════════════════════════════════════
    // Error
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Logs when a SQLite connection attempt fails.
    /// </summary>
    [MessageLogging(EventId = 79740, Level = LogLevel.Error, Message = "SQLite connection failed for '{connectionName}': {errorMessage}")]
    public static partial IGenericMessage ConnectionFailed(ILogger<T> logger, string connectionName, string errorMessage);

    /// <summary>
    /// Logs when the factory receives null configuration.
    /// </summary>
    [MessageLogging(EventId = 29741, Level = LogLevel.Error, Message = "SqliteConnectionFactory received null configuration")]
    public static partial IGenericMessage ConfigurationNull(ILogger<T> logger);

    /// <summary>
    /// Logs when an invalid configuration type is passed to the factory.
    /// </summary>
    [MessageLogging(EventId = 29742, Level = LogLevel.Error, Message = "Invalid configuration type for SQLite factory. Expected SqliteConnectionConfiguration, got '{actualType}'")]
    public static partial IGenericMessage InvalidConfigurationType(ILogger<T> logger, string actualType);

    /// <summary>
    /// Logs when SQLite connection creation fails.
    /// </summary>
    [MessageLogging(EventId = 69743, Level = LogLevel.Error, Message = "Failed to create SQLite connection for '{connectionName}': {errorMessage}")]
    public static partial IGenericMessage CreationFailed(ILogger<T> logger, string connectionName, string errorMessage);

    /// <summary>
    /// Logs when a secret manager is not found by name.
    /// </summary>
    [MessageLogging(EventId = 39744, Level = LogLevel.Error, Message = "Secret manager '{secretManagerName}' not found for SQLite connection '{connectionName}'")]
    public static partial IGenericMessage SecretManagerNotFound(ILogger<T> logger, string connectionName, string secretManagerName);

    /// <summary>
    /// Logs when a secret key is not found in the secret manager.
    /// </summary>
    [MessageLogging(EventId = 39745, Level = LogLevel.Error, Message = "Secret '{secretKeyName}' not found for SQLite connection '{connectionName}'")]
    public static partial IGenericMessage SecretNotFound(ILogger<T> logger, string connectionName, string secretKeyName);

    /// <summary>
    /// Logs when no POCO mapper is found for a type.
    /// </summary>
    [MessageLogging(EventId = 99746, Level = LogLevel.Error, Message = "No POCO mapper found for type '{typeName}' ({typeFullName}). Add [GenerateMapper] to the type.")]
    public static partial IGenericMessage NoMapperFound(ILogger<T> logger, string typeName, string typeFullName);

    /// <summary>
    /// Logs when POCO mapping fails.
    /// </summary>
    [MessageLogging(EventId = 99747, Level = LogLevel.Error, Message = "Failed to map type '{typeName}': {errorMessage}")]
    public static partial IGenericMessage MappingFailed(ILogger<T> logger, string typeName, string errorMessage);

    /// <summary>
    /// Logs when SQL execution fails.
    /// </summary>
    [MessageLogging(EventId = 79748, Level = LogLevel.Error, Message = "SQLite execution failed on '{connectionName}': {errorMessage}")]
    public static partial IGenericMessage ExecutionFailed(ILogger<T> logger, string connectionName, string errorMessage);

    /// <summary>
    /// Logs when the DataSource path is missing or empty.
    /// </summary>
    [MessageLogging(EventId = 69749, Level = LogLevel.Error, Message = "SQLite DataSource is missing or empty for connection '{connectionName}' — cannot create connection string")]
    public static partial IGenericMessage DataSourceMissing(ILogger<T> logger, string connectionName);

    // ═══════════════════════════════════════════════════════════════════════════
    // Trace — transaction operation entry points
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Logs when entering Execute on a transaction.
    /// </summary>
    [MessageLogging(EventId = 11024, Level = LogLevel.Trace, Message = "Entering SqliteDataConnectionTransaction.Execute for '{connectionName}'")]
    public static partial IGenericMessage TraceTransactionExecuteEntry(ILogger<T> logger, string connectionName);

    /// <summary>
    /// Logs when entering Commit on a transaction.
    /// </summary>
    [MessageLogging(EventId = 11025, Level = LogLevel.Trace, Message = "Entering SqliteDataConnectionTransaction.Commit for '{connectionName}'")]
    public static partial IGenericMessage TraceTransactionCommitEntry(ILogger<T> logger, string connectionName);

    /// <summary>
    /// Logs when entering Rollback on a transaction.
    /// </summary>
    [MessageLogging(EventId = 11026, Level = LogLevel.Trace, Message = "Entering SqliteDataConnectionTransaction.Rollback for '{connectionName}'")]
    public static partial IGenericMessage TraceTransactionRollbackEntry(ILogger<T> logger, string connectionName);

    // ═══════════════════════════════════════════════════════════════════════════
    // Warning — exception-carrying
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Logs when the implicit rollback in DisposeAsync fails (log-and-swallow: disposal must not throw).
    /// </summary>
    [MessageLogging(EventId = 11030, Level = LogLevel.Warning, Message = "SQLite implicit rollback during DisposeAsync failed for '{connectionName}' — connection may have already been closed or the transaction already completed")]
    public static partial IGenericMessage DisposeRollbackFailed(ILogger<T> logger, Exception ex, string connectionName);

    // ═══════════════════════════════════════════════════════════════════════════
    // Error — exception-carrying variants (preserve full stack/inner exception)
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Logs when SQL execution fails, chaining the caught exception for full stack capture.
    /// </summary>
    [MessageLogging(EventId = 79751, Level = LogLevel.Error, Message = "SQLite execution failed on '{connectionName}'")]
    public static partial IGenericMessage ExecutionFailedWithException(ILogger<T> logger, Exception ex, string connectionName);

    /// <summary>
    /// Logs when opening a connection fails, chaining the caught exception.
    /// </summary>
    [MessageLogging(EventId = 79752, Level = LogLevel.Error, Message = "SQLite connection failed for '{connectionName}'")]
    public static partial IGenericMessage ConnectionFailedWithException(ILogger<T> logger, Exception ex, string connectionName);

    /// <summary>
    /// Logs when connection creation fails, chaining the caught exception.
    /// </summary>
    [MessageLogging(EventId = 69753, Level = LogLevel.Error, Message = "Failed to create SQLite connection for '{connectionName}'")]
    public static partial IGenericMessage CreationFailedWithException(ILogger<T> logger, Exception ex, string connectionName);

    /// <summary>
    /// Logs when a translator catch block fires, chaining the caught exception.
    /// Called from translator catch blocks (which use NullLogger — ensures the exception is
    /// formally observed even when no live logger is wired to the translator).
    /// </summary>
    [MessageLogging(EventId = 11027, Level = LogLevel.Error, Message = "SQLite {translatorName} translator failed: {errorMessage}")]
    public static partial IGenericMessage TranslationFailed(ILogger<T> logger, Exception ex, string translatorName, string errorMessage);

    // ═══════════════════════════════════════════════════════════════════════════
    // Health Probe Events (ISupportsHealthProbe)
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Traces entry into the SqliteConnection.Probe method.
    /// </summary>
    [MessageLogging(EventId = 11028, Level = LogLevel.Trace, Message = "Entering SqliteConnection.Probe for '{connectionName}'")]
    public static partial IGenericMessage TraceProbeEntry(ILogger<T> logger, string connectionName);

    /// <summary>
    /// Logs when a health probe (SELECT 1) succeeds.
    /// </summary>
    [MessageLogging(EventId = 11029, Level = LogLevel.Debug, Message = "Health probe succeeded for connection '{connectionName}'")]
    public static partial IGenericMessage ProbeSucceeded(ILogger<T> logger, string connectionName);

    /// <summary>Logs that a query's join names an identifier that is not a plain name (FDW-4991): it is refused, never written into the statement.</summary>
    [MessageLogging(
        EventId = 21021,
        Level = LogLevel.Error,
        Message = "Query on container '{containerName}' names '{identifier}' in a join, which is not a plain name (letters, digits and underscores, not starting with a digit)",
        ClientMessage = "The query on '{containerName}' names '{identifier}' in a join, which is not a plain name: use letters, digits and underscores, not starting with a digit")]
    public static partial IGenericMessage JoinIdentifierInvalid(
        ILogger<T> logger,
        string containerName,
        string identifier);

    /// <summary>
    /// Logs a query that pages its rows with no ordering when its container declares no primary key to order by (FDW-3454).
    /// </summary>
    [MessageLogging(
        EventId = 21020,
        Level = LogLevel.Error,
        Message = "Query on container '{containerName}' pages its rows with no ordering, and the container declares no primary key to order them by; state an ordering",
        ClientMessage = "The query on '{containerName}' pages its rows with no ordering, and '{containerName}' declares no primary key to order them by; state an ordering")]
    public static partial IGenericMessage PagedQueryHasNoOrder(ILogger<T> logger, string containerName);

    /// <summary>Logs a row whose key is in use already (FDW-10657). Category Conflict (409).</summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="ex">The error of the database.</param>
    /// <param name="connectionName">The name of the connection.</param>
    /// <param name="errorMessage">The database's own message.</param>
    /// <returns>The message for the failure.</returns>
    [MessageLogging(EventId = 40001, Level = LogLevel.Error, Message = "SQLite unique constraint violated on '{connectionName}': {errorMessage}", ClientMessage = "A row with the same key exists already")]
    public static partial IGenericMessage UniqueViolation(ILogger<T> logger, Exception ex, string connectionName, string errorMessage);

    /// <summary>Logs a row that a foreign key refuses (FDW-10657). Category Conflict (409). SQLite does not tell which foreign key.</summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="ex">The error of the database.</param>
    /// <param name="connectionName">The name of the connection.</param>
    /// <returns>The message for the failure.</returns>
    [MessageLogging(EventId = 40002, Level = LogLevel.Error, Message = "SQLite foreign key constraint violated on '{connectionName}'", ClientMessage = "A foreign key refused the row")]
    public static partial IGenericMessage ForeignKeyViolation(ILogger<T> logger, Exception ex, string connectionName);

    /// <summary>Logs a row with no value in a required column (FDW-10657). Category Internal (500), as on SQL Server.</summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="ex">The error of the database.</param>
    /// <param name="connectionName">The name of the connection.</param>
    /// <param name="errorMessage">The database's own message.</param>
    /// <returns>The message for the failure.</returns>
    [MessageLogging(EventId = 90000, Level = LogLevel.Error, Message = "SQLite refused a NULL in a required column on '{connectionName}': {errorMessage}", ClientMessage = "A required column got no value")]
    public static partial IGenericMessage NullViolation(ILogger<T> logger, Exception ex, string connectionName, string errorMessage);

    /// <summary>Logs a row that a CHECK constraint refuses (FDW-10657). Category Internal (500), as on SQL Server.</summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="ex">The error of the database.</param>
    /// <param name="connectionName">The name of the connection.</param>
    /// <param name="errorMessage">The database's own message.</param>
    /// <returns>The message for the failure.</returns>
    [MessageLogging(EventId = 90001, Level = LogLevel.Error, Message = "SQLite CHECK constraint violated on '{connectionName}': {errorMessage}", ClientMessage = "A CHECK constraint refused the row")]
    public static partial IGenericMessage CheckViolation(ILogger<T> logger, Exception ex, string connectionName, string errorMessage);

    /// <summary>Logs a statement with a fault, in itself or in its data (FDW-10661). Category Validation (400), as on SQL Server.</summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="ex">The error of the database.</param>
    /// <param name="connectionName">The name of the connection.</param>
    /// <param name="errorCode">The extended result code of the error.</param>
    /// <param name="errorMessage">The database's own message.</param>
    /// <returns>The message for the failure.</returns>
    [MessageLogging(EventId = 22007, Level = LogLevel.Error, Message = "SQLite rejected the statement with error {errorCode} on '{connectionName}': {errorMessage}", ClientMessage = "SQLite rejected the statement with error {errorCode}")]
    public static partial IGenericMessage StatementFailed(ILogger<T> logger, Exception ex, string connectionName, int errorCode, string errorMessage);

    /// <summary>Logs a lock another connection has (FDW-10661). Category Transient (503), as on SQL Server.</summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="ex">The error of the database.</param>
    /// <param name="connectionName">The name of the connection.</param>
    /// <param name="errorMessage">The database's own message.</param>
    /// <returns>The message for the failure.</returns>
    [MessageLogging(EventId = 81001, Level = LogLevel.Error, Message = "SQLite could not get a lock on '{connectionName}': {errorMessage}", ClientMessage = "The database is locked.")]
    public static partial IGenericMessage DatabaseLocked(ILogger<T> logger, Exception ex, string connectionName, string errorMessage);

    /// <summary>Logs a write to a database that is read-only for this connection (FDW-10661). Category Configuration (500), as a missing permission on SQL Server.</summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="ex">The error of the database.</param>
    /// <param name="connectionName">The name of the connection.</param>
    /// <param name="errorMessage">The database's own message.</param>
    /// <returns>The message for the failure.</returns>
    [MessageLogging(EventId = 69001, Level = LogLevel.Error, Message = "SQLite refused a write on '{connectionName}': {errorMessage}", ClientMessage = "The database is read only.")]
    public static partial IGenericMessage DatabaseReadOnly(ILogger<T> logger, Exception ex, string connectionName, string errorMessage);
}
