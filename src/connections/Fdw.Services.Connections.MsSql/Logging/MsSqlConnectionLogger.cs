using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.MsSql.Logging;

/// <summary>
/// Static logger class for MsSql connection operations using MessageLogging infrastructure.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("MSSQL")]
public static partial class MsSqlConnectionLogger<T>
{
    /// <summary>
    /// Logs when SQL connection fails with details.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="details">The error details.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(EventId = 71001, Level = LogLevel.Error, Message = "SQL connection failed with details: {details}")]
    public static partial IGenericMessage ConnectionFailedWithDetails(ILogger<T> logger, string details);

    /// <summary>
    /// Logs when SQL execution fails.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(EventId = 90001, Level = LogLevel.Error, Message = "SQL execution failed")]
    public static partial IGenericMessage SqlExecutionFailed(ILogger<T> logger);

    /// <summary>
    /// Logs when executing SQL command.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="commandText">The SQL command text.</param>
    /// <param name="parameterCount">The number of parameters.</param>
    /// <returns>A generic message containing the information.</returns>
    [MessageLogging(EventId = 11014, Level = LogLevel.Debug, Message = "Executing SQL command: {commandText} with {parameterCount} parameters")]
    public static partial IGenericMessage ExecutingSqlCommand(ILogger<T> logger, string commandText, int parameterCount);

    /// <summary>
    /// Logs when SQL command is executed successfully.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="commandText">The SQL command text.</param>
    /// <param name="rowsAffected">The number of rows affected.</param>
    /// <returns>A generic message containing the information.</returns>
    [MessageLogging(EventId = 11015, Level = LogLevel.Debug, Message = "SQL command executed: {commandText}, {rowsAffected} rows affected")]
    public static partial IGenericMessage SqlCommandExecuted(ILogger<T> logger, string commandText, int rowsAffected);

    /// <summary>
    /// Logs when SQL execution encounters an error.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="commandText">The SQL command text.</param>
    /// <param name="errorMessage">The error message.</param>
    /// <param name="errorNumber">The SQL error number.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(EventId = 71002, Level = LogLevel.Error, Message = "SQL execution error on '{commandText}': {errorMessage} (Error {errorNumber})")]
    public static partial IGenericMessage SqlExecutionError(ILogger<T> logger, string commandText, string errorMessage, int errorNumber);

    /// <summary>
    /// Logs when an execution exception occurs.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="commandText">The SQL command text.</param>
    /// <param name="exceptionMessage">The exception message.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(EventId = 71003, Level = LogLevel.Error, Message = "Execution exception on '{commandText}': {exceptionMessage}")]
    public static partial IGenericMessage ExecutionException(ILogger<T> logger, string commandText, string exceptionMessage);

    /// <summary>
    /// Logs when opening a connection.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="connectionType">The connection type.</param>
    /// <returns>A generic message containing the information.</returns>
    [MessageLogging(EventId = 11016, Level = LogLevel.Debug, Message = "Opening connection: {connectionType}")]
    public static partial IGenericMessage OpeningConnection(ILogger<T> logger, string connectionType);

    /// <summary>
    /// Logs when connection is successfully opened.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="connectionType">The connection type.</param>
    /// <returns>A generic message containing the information.</returns>
    [MessageLogging(EventId = 11017, Level = LogLevel.Information, Message = "Connection opened successfully: {connectionType}")]
    public static partial IGenericMessage ConnectionOpened(ILogger<T> logger, string connectionType);

    /// <summary>
    /// Logs when connection fails.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="connectionType">The connection type.</param>
    /// <param name="errorMessage">The error message.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(EventId = 70000, Level = LogLevel.Error, Message = "Connection failed for {connectionType}: {errorMessage}")]
    public static partial IGenericMessage ConnectionFailed(ILogger<T> logger, string connectionType, string errorMessage);

    /// <summary>
    /// Logs when closing a connection.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="connectionType">The connection type.</param>
    /// <returns>A generic message containing the information.</returns>
    [MessageLogging(EventId = 11018, Level = LogLevel.Debug, Message = "Closing connection: {connectionType}")]
    public static partial IGenericMessage ClosingConnection(ILogger<T> logger, string connectionType);

    /// <summary>
    /// Logs when connection is successfully closed.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="connectionType">The connection type.</param>
    /// <returns>A generic message containing the information.</returns>
    [MessageLogging(EventId = 11019, Level = LogLevel.Information, Message = "Connection closed successfully: {connectionType}")]
    public static partial IGenericMessage ConnectionClosed(ILogger<T> logger, string connectionType);

    /// <summary>
    /// Logs when disconnection fails.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="connectionType">The connection type.</param>
    /// <param name="errorMessage">The error message.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(EventId = 71004, Level = LogLevel.Warning, Message = "Disconnection failed for {connectionType}: {errorMessage}")]
    public static partial IGenericMessage DisconnectionFailed(ILogger<T> logger, string connectionType, string errorMessage);

    // Why the internal band: a type with no mapper is a wiring defect, not a missing resource, and a 3xxxx number answers
    // the caller with a 404.
    /// <summary>
    /// Logs when no POCO mapper is found for a type.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="typeName">The type name.</param>
    /// <param name="typeFullName">The full type name.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 90003,
        Level = LogLevel.Error,
        Message = "No POCO mapper found for type '{typeName}' (full name: '{typeFullName}'). Add [GenerateMapper] attribute to the type or create a manual PocoMapperBase implementation.")]
    public static partial IGenericMessage NoMapperFound(ILogger<T> logger, string typeName, string typeFullName);

    /// <summary>
    /// Logs when POCO mapping fails.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="typeName">The type name.</param>
    /// <param name="errorMessage">The error message.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 90002,
        Level = LogLevel.Error,
        Message = "Failed to map type '{typeName}': {errorMessage}")]
    public static partial IGenericMessage MappingFailed(ILogger<T> logger, string typeName, string errorMessage);

    /// <summary>
    /// Logs when SQL execution fails with the caught exception.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="ex">The caught exception.</param>
    /// <param name="commandText">The SQL command text that failed.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 71005,
        Level = LogLevel.Error,
        Message = "SQL execution failed for command: {commandText}")]
    public static partial IGenericMessage SqlExecutionFailedWithMessage(ILogger<T> logger, Exception ex, string commandText);

    /// <summary>
    /// Logs a command, a commit or a rollback asked of a unit of work that had already ended (FDW-10131).
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(EventId = 41014, Level = LogLevel.Error, Message = "The SQL Server unit of work was used after it had ended")]
    public static partial IGenericMessage UnitOfWorkNoLongerActive(ILogger<T> logger);

    /// <summary>
    /// Logs a command a unit of work cannot run: no translator takes its kind, and it does not expand into commands that have one (FDW-10131).
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="commandType">The kind of command.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(EventId = 90005, Level = LogLevel.Error, Message = "A SQL Server unit of work cannot run a '{commandType}' command: no translator takes it, and it does not expand into commands that have one")]
    public static partial IGenericMessage CommandNotSupportedInUnitOfWork(ILogger<T> logger, string commandType);

    /// <summary>
    /// Logs a translator that answered neither a command nor a reason (FDW-10131).
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="commandType">The kind of command that was translated.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(EventId = 91014, Level = LogLevel.Error, Message = "The translator of '{commandType}' commands answered no SQL command and gave no reason")]
    public static partial IGenericMessage TranslationGaveNoCommand(ILogger<T> logger, string commandType);

    /// <summary>
    /// Logs when bulk copy operation fails with the caught exception.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="ex">The caught exception.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 70001,
        Level = LogLevel.Error,
        Message = "Bulk copy operation failed")]
    public static partial IGenericMessage BulkCopyFailed(ILogger<T> logger, Exception ex);

    /// <summary>
    /// Logs when connection to SQL Server fails with the caught exception.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="ex">The caught exception.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 71007,
        Level = LogLevel.Error,
        Message = "Failed to connect to SQL Server")]
    public static partial IGenericMessage ConnectFailed(ILogger<T> logger, Exception ex);

    /// <summary>
    /// Logs when disconnection from SQL Server fails with the caught exception.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="ex">The caught exception.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 71008,
        Level = LogLevel.Error,
        Message = "Failed to disconnect from SQL Server")]
    public static partial IGenericMessage DisconnectFailed(ILogger<T> logger, Exception ex);

    /// <summary>
    /// Logs when discovery capability test fails.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="errorMessage">The error message.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 71009,
        Level = LogLevel.Error,
        Message = "Discovery capability test failed: {errorMessage}")]
    public static partial IGenericMessage DiscoveryTestFailed(ILogger<T> logger, string errorMessage);

    /// <summary>
    /// Logs when schema discovery fails.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="errorMessage">The error message.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 71010,
        Level = LogLevel.Error,
        Message = "Failed to discover schemas: {errorMessage}")]
    public static partial IGenericMessage SchemaDiscoveryFailed(ILogger<T> logger, string errorMessage);

    /// <summary>
    /// Logs when container discovery fails.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="schemaName">The schema name.</param>
    /// <param name="errorMessage">The error message.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 71011,
        Level = LogLevel.Error,
        Message = "Failed to discover containers in schema '{schemaName}': {errorMessage}")]
    public static partial IGenericMessage ContainerDiscoveryInSchemaFailed(ILogger<T> logger, string schemaName, string errorMessage);

    /// <summary>
    /// Logs when column discovery fails.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="schemaName">The schema name.</param>
    /// <param name="objectName">The object name.</param>
    /// <param name="errorMessage">The error message.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 71012,
        Level = LogLevel.Error,
        Message = "Failed to discover columns for '{schemaName}.{objectName}': {errorMessage}")]
    public static partial IGenericMessage ColumnDiscoveryFailed(ILogger<T> logger, string schemaName, string objectName, string errorMessage);

    /// <summary>
    /// Logs when container discovery fails.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="schemaName">The schema name.</param>
    /// <param name="objectName">The object name.</param>
    /// <param name="errorMessage">The error message.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 71013,
        Level = LogLevel.Error,
        Message = "Failed to discover container '{schemaName}.{objectName}': {errorMessage}")]
    public static partial IGenericMessage ContainerObjectDiscoveryFailed(ILogger<T> logger, string schemaName, string objectName, string errorMessage);

    /// <summary>
    /// Logs when primary key discovery fails.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="errorMessage">The error message.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 71014,
        Level = LogLevel.Error,
        Message = "Failed to discover primary key: {errorMessage}")]
    public static partial IGenericMessage PrimaryKeyDiscoveryFailed(ILogger<T> logger, string errorMessage);

    /// <summary>
    /// Logs when index discovery fails.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="errorMessage">The error message.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 71015,
        Level = LogLevel.Error,
        Message = "Failed to discover indexes: {errorMessage}")]
    public static partial IGenericMessage IndexDiscoveryFailed(ILogger<T> logger, string errorMessage);

    /// <summary>
    /// Logs when object is not found.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="schemaName">The schema name.</param>
    /// <param name="objectName">The object name.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 31003,
        Level = LogLevel.Error,
        Message = "Object '{schemaName}.{objectName}' not found")]
    public static partial IGenericMessage ObjectNotFound(ILogger<T> logger, string schemaName, string objectName);

    /// <summary>
    /// Logs when authentication validation fails.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 69002,
        Level = LogLevel.Error,
        Message = "Authentication validation failed")]
    public static partial IGenericMessage AuthValidationFailed(ILogger<T> logger);

    /// <summary>
    /// Logs when authentication processing fails.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 69003,
        Level = LogLevel.Error,
        Message = "Failed to process authentication")]
    public static partial IGenericMessage AuthProcessingFailed(ILogger<T> logger);

    // ═══════════════════════════════════════════════════════════════════════════
    // SQL Error Handler Events (3020-3026)
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Logs when a SQL permission denied error (229) occurs.
    /// </summary>
    [MessageLogging(EventId = 69001, Level = LogLevel.Error, Message = "SQL permission denied on '{commandText}'")]
    public static partial IGenericMessage PermissionDenied(ILogger<T> logger, Exception ex, string commandText);

    /// <summary>
    /// Logs a statement that reached outside its session's own database (916, 15274, 15562; FDW-10829).
    /// </summary>
    [MessageLogging(EventId = 100829, Level = LogLevel.Error,
        Message = "The statement reached outside the database of its connection, which SQL Server refused: '{commandText}'. Give the other database a connection and a data store of its own, with a login of its own; or the operator of the host lists this connection's Id in the setting MsSql:ConnectionsThatMayReachOtherDatabases",
        ClientMessage = "The statement reached outside the database of its connection. Give the other database a connection and a data store of its own, with a login of its own; or the operator of the host lists this connection's Id in the setting MsSql:ConnectionsThatMayReachOtherDatabases")]
    public static partial IGenericMessage OtherDatabaseRefused(ILogger<T> logger, Exception ex, string commandText);

    /// <summary>
    /// Logs when a SQL object is not found (error 208).
    /// </summary>
    [MessageLogging(EventId = 30000, Level = LogLevel.Error, Message = "SQL object not found on '{commandText}'")]
    public static partial IGenericMessage SqlObjectNotFound(ILogger<T> logger, Exception ex, string commandText);

    /// <summary>
    /// Logs when a SQL login fails (error 18456).
    /// </summary>
    [MessageLogging(EventId = 71037, Level = LogLevel.Error, Message = "SQL login failed on '{commandText}'", ClientMessage = "The SQL Server login was refused.")]
    public static partial IGenericMessage SqlLoginFailed(ILogger<T> logger, Exception ex, string commandText);

    /// <summary>
    /// Logs when a SQL Server instance is unreachable (errors -1, 2, 53).
    /// </summary>
    [MessageLogging(EventId = 71016, Level = LogLevel.Error, Message = "SQL Server unreachable on '{commandText}'", ClientMessage = "SQL Server was not reached.")]
    public static partial IGenericMessage SqlServerUnreachable(ILogger<T> logger, Exception ex, string commandText);

    /// <summary>
    /// Logs when the driver failed before SQL Server answered (error number 0): the sign-in or the connection could not be made, such as "Cannot generate SSPI
    /// context" or a certificate the driver does not trust (FDW-8826). The server refused nothing, so it is a fault of the store's side and not of the request. The
    /// message carries the command text only; the driver's own words stay on the exception, because they can carry what the connection was given.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="ex">The SQL exception the driver raised.</param>
    /// <param name="commandText">The SQL command text, or the connect text, that was running.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(EventId = 71052, Level = LogLevel.Error, Message = "SQL Server could not be signed in to or reached on '{commandText}': the driver failed before the server answered", ClientMessage = "SQL Server could not be signed in to or reached.")]
    public static partial IGenericMessage SqlConnectionNotEstablished(ILogger<T> logger, Exception ex, string commandText);

    /// <summary>
    /// Logs when a SQL deadlock occurs (error 1205).
    /// </summary>
    [MessageLogging(EventId = 81000, Level = LogLevel.Error, Message = "SQL deadlock on '{commandText}'", ClientMessage = "The database stopped the statement because of a deadlock.")]
    public static partial IGenericMessage SqlDeadlock(ILogger<T> logger, Exception ex, string commandText);

    /// <summary>
    /// Logs when a statement ran past its time limit (error -2).
    /// </summary>
    [MessageLogging(EventId = 111001, Level = LogLevel.Error, Message = "SQL query timeout on '{commandText}'", ClientMessage = "The database did not answer in time.")]
    public static partial IGenericMessage SqlQueryTimeout(ILogger<T> logger, Exception ex, string commandText);

    /// <summary>
    /// Logs when a lock was not granted within the session's lock timeout (error 1222, FDW-10131). Another session held the rows; the same statement can succeed later.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="ex">The SQL exception.</param>
    /// <param name="commandText">The SQL command text that failed.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(EventId = 81002, Level = LogLevel.Error, Message = "SQL Server did not grant a lock in time on '{commandText}'", ClientMessage = "The database did not give a lock in time.")]
    public static partial IGenericMessage SqlLockTimeout(ILogger<T> logger, Exception ex, string commandText);

    /// <summary>
    /// Logs when SQL Server rejected the statement or its data on a working connection (severity 11 to 16, no handler of its own for the number): a
    /// syntax error, a divide by zero, a conversion or truncation, an error the script raised (FDW-4361). Retrying the same statement fails the same way.
    /// </summary>
    [MessageLogging(EventId = 22007, Level = LogLevel.Error, Message = "SQL Server rejected the statement with error {errorNumber} on '{commandText}': {errorMessage}", ClientMessage = "SQL Server rejected the statement with error {errorNumber}")]
    public static partial IGenericMessage SqlStatementFailed(ILogger<T> logger, Exception ex, string commandText, int errorNumber, string errorMessage);

    /// <summary>
    /// Logs when SQL Server could not plan a statement because no index of its table satisfies the statement's index hint (error 8622, FDW-9487): a
    /// configuration write forces a seek on the key it matches on, so the database lacks that key's index. Why 61007: the Configuration category (500); the
    /// database the service runs on is built wrong, and the caller cannot correct it.
    /// </summary>
    [MessageLogging(EventId = 61007, Level = LogLevel.Error,
        Message = "SQL Server could not plan '{commandText}': no index of its table satisfies the statement's index hint (error 8622); the database lacks the index on the key the write matches on")]
    public static partial IGenericMessage SqlIndexHintUnsatisfiable(ILogger<T> logger, Exception ex, string commandText);

    /// <summary>
    /// Logs an unhandled SQL error with full context for diagnosis.
    /// </summary>
    [MessageLogging(EventId = 71017, Level = LogLevel.Error, Message = "Unhandled SQL error {errorNumber} on '{commandText}': {errorMessage}", ClientMessage = "SQL Server raised error {errorNumber}")]
    public static partial IGenericMessage UnhandledSqlError(ILogger<T> logger, Exception ex, string commandText, int errorNumber, string errorMessage);

    /// <summary>
    /// Logs when a unique index or unique constraint refused a row (errors 2601, 2627): the row already exists.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="ex">The SQL exception.</param>
    /// <param name="commandText">The SQL command text that failed.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(EventId = 40001, Level = LogLevel.Error, Message = "SQL unique constraint violated on '{commandText}'", ClientMessage = "A row with the same key exists already")]
    public static partial IGenericMessage SqlUniqueViolation(ILogger<T> logger, Exception ex, string commandText);

    /// <summary>
    /// Logs when a row-level security block predicate refused a write (error 33504): the caller's tenant may not write that row (FDW-4193).
    /// The number is in the Forbidden band (category 10), so the failure is read as forbidden and never as a fault of the server or a dependency.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="ex">The SQL exception.</param>
    /// <param name="commandText">The SQL command text that failed.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(EventId = 100011, Level = LogLevel.Warning, Message = "SQL refused a write on '{commandText}': the row-level security policy of the target does not allow it for the caller")]
    public static partial IGenericMessage SqlBlockPredicateViolation(ILogger<T> logger, Exception ex, string commandText);

    /// <summary>
    /// Logs the sweep of a staged key set refused because the stage did not hold the rows the load appended (FDW-4956); nothing was flagged.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="ex">The SQL exception.</param>
    /// <param name="counts">The database's words: the rows the stage holds for the load and the rows it appended.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(EventId = 41009, Level = LogLevel.Error, Message = "The absent-key sweep was refused and flagged nothing: {counts}")]
    public static partial IGenericMessage SqlStageRowCountMismatch(ILogger<T> logger, Exception ex, string counts);

    /// <summary>
    /// Logs when a foreign key constraint refused a statement (error 547): a referenced row is missing, or the row is still referenced.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="ex">The SQL exception.</param>
    /// <param name="commandText">The SQL command text that failed.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(EventId = 40000, Level = LogLevel.Error, Message = "SQL foreign key constraint violated on '{commandText}'", ClientMessage = "A foreign key refused the row")]
    public static partial IGenericMessage SqlReferenceViolation(ILogger<T> logger, Exception ex, string commandText);

    /// <summary>
    /// Logs when a CHECK constraint refused a row (error 547, FDW-10588): the same row is refused again, so it is not a conflict.
    /// Why 90004: the Internal category (500), as for a NULL in a required column; validation did not catch the row first.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="ex">The SQL exception.</param>
    /// <param name="commandText">The SQL command text that failed.</param>
    /// <param name="errorMessage">The server's own message, with the constraint's name.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(EventId = 90004, Level = LogLevel.Error, Message = "SQL CHECK constraint violated on '{commandText}': {errorMessage}", ClientMessage = "A CHECK constraint refused the row")]
    public static partial IGenericMessage SqlCheckViolation(ILogger<T> logger, Exception ex, string commandText, string errorMessage);

    /// <summary>
    /// Logs when the server refused a statement because of how the application built it (a NULL for a column that
    /// requires a value, a request over the parameter limit): the same statement fails again, so it is not retryable.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="ex">The SQL exception.</param>
    /// <param name="commandText">The SQL command text that failed.</param>
    /// <param name="errorNumber">The SQL error number.</param>
    /// <param name="errorMessage">The server's own message.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(EventId = 90000, Level = LogLevel.Error, Message = "SQL Server refused the statement with error {errorNumber} on '{commandText}': {errorMessage}", ClientMessage = "SQL Server refused the statement with error {errorNumber}")]
    public static partial IGenericMessage SqlStatementRefused(ILogger<T> logger, Exception ex, string commandText, int errorNumber, string errorMessage);

    /// <summary>
    /// Logs when the target database is unavailable to this login (errors 4060, 4064) --
    /// the database does not exist, was dropped and recreated, or the login has no user
    /// mapped in it (distinct from error 18456, a server-level authentication failure).
    /// </summary>
    [MessageLogging(EventId = 71022, Level = LogLevel.Error, Message = "SQL database unavailable to this login on '{commandText}'", ClientMessage = "The database is not available to the connection's login.")]
    public static partial IGenericMessage SqlDatabaseUnavailable(ILogger<T> logger, Exception ex, string commandText);

    /// <summary>
    /// Logs when a connection is stale (disposed) and needs to be recreated from the provider.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="connectionName">The name of the stale connection.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(EventId = 41000, Level = LogLevel.Error, Message = "Connection '{connectionName}' is stale (disposed) — recreate from provider")]
    public static partial IGenericMessage ConnectionStale(ILogger<T> logger, string connectionName);

    // ═══════════════════════════════════════════════════════════════════════════
    // Trace-Level Connection Diagnostic Events (3015-3018)
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Logs the translated SQL before the connection is opened. Parameter values are not included.
    /// </summary>
    // Why Trace, not Information: this fires once per query and ExecutingSqlCommand logs the same
    // CommandText at Debug a few lines later, so Information only duplicated every statement into production.
    [MessageLogging(EventId = 11020, Level = LogLevel.Trace, Message = "SQL command built: {commandText}")]
    public static partial IGenericMessage TraceExecuteEntry(ILogger<T> logger, string commandText);

    /// <summary>
    /// Traces entry into the MsSqlConnection.Connect method with target details.
    /// </summary>
    [MessageLogging(EventId = 11021, Level = LogLevel.Trace, Message = "MsSqlConnection.Connect opening connection to '{server}' database '{database}'")]
    public static partial IGenericMessage TraceConnectEntry(ILogger<T> logger, string server, string database);

    /// <summary>
    /// Traces the actual connection details after SqlConnection.OpenAsync completes.
    /// DataSource and Database are resolved by the driver after the TCP handshake.
    /// </summary>
    [MessageLogging(EventId = 11022, Level = LogLevel.Trace, Message = "MsSqlConnection opened: DataSource='{dataSource}', Database='{database}'")]
    public static partial IGenericMessage TraceConnectionOpened(ILogger<T> logger, string dataSource, string database);

    /// <summary>
    /// Traces entry into the MsSqlConnection.Disconnect method.
    /// </summary>
    [MessageLogging(EventId = 11023, Level = LogLevel.Trace, Message = "Entering MsSqlConnection.Disconnect")]
    public static partial IGenericMessage TraceDisconnectEntry(ILogger<T> logger);

    /// <summary>
    /// Traces entry into the MsSqlConnection.TestConnection method.
    /// </summary>
    [MessageLogging(EventId = 11024, Level = LogLevel.Trace, Message = "Entering MsSqlConnection.TestConnection")]
    public static partial IGenericMessage TraceTestConnectionEntry(ILogger<T> logger);

    /// <summary>
    /// Traces when tenant SESSION_CONTEXT is set on a pooled connection.
    /// </summary>
    [MessageLogging(EventId = 11025, Level = LogLevel.Trace, Message = "Set SESSION_CONTEXT TenantId='{tenantId}' on pooled connection")]
    public static partial IGenericMessage TraceTenantContextSet(ILogger<T> logger, string tenantId);

    /// <summary>
    /// Traces when a pooled connection is opened under an explicit system elevation that belongs to
    /// no tenant: SESSION_CONTEXT('System') = '1' and nothing else.
    /// </summary>
    [MessageLogging(EventId = 11034, Level = LogLevel.Trace, Message = "Set SESSION_CONTEXT System='1' on pooled connection")]
    public static partial IGenericMessage TraceSystemContextSet(ILogger<T> logger);

    /// <summary>
    /// Traces when a pooled connection is opened under an explicit system elevation working for a
    /// tenant — a background run — so rows it writes default to that tenant.
    /// </summary>
    [MessageLogging(EventId = 11026, Level = LogLevel.Trace, Message = "Set SESSION_CONTEXT System='1' TenantId='{tenantId}' on pooled connection")]
    public static partial IGenericMessage TraceSystemContextSetForTenant(ILogger<T> logger, string tenantId);

    /// <summary>
    /// Reports that this connection opened with SESSION_CONTEXT('UserId') set to the reserved
    /// NoAccessPrincipalId, because no system-elevated or Guid-identified context was available.
    /// </summary>
    /// <remarks>
    /// Why Warning: this is the one connection state that fails silently. The deny principal reaches
    /// only <c>fn_TenantFilter</c>'s shared-row branch, so every read on it succeeds and
    /// returns a PARTIAL result — every tenant-scoped and every restricted row silently absent. A
    /// caller cannot tell that from "those rows do not exist", which sends the next person hunting a
    /// seed or mapper bug. Either something forgot to elevate, or a genuinely anonymous caller is
    /// reading; both are worth seeing, and neither is visible at Trace, which production filters out.
    /// <c>dataSource</c>/<c>database</c> name which server/database this happened on — there is no
    /// request/correlation id threaded into the connection layer to name the triggering call.
    /// </remarks>
    [MessageLogging(EventId = 11067, Level = LogLevel.Warning, Message = "Connection to '{dataSource}'/'{database}' opened as the deny principal ({reason}): reads on it return only shared rows, with tenant-scoped and restricted rows silently absent")]
    public static partial IGenericMessage NoAccessPrincipalContextSet(ILogger<T> logger, string dataSource, string database, string reason);

    /// <summary>
    /// Logs when setting tenant SESSION_CONTEXT fails.
    /// </summary>
    [MessageLogging(EventId = 71018, Level = LogLevel.Error, Message = "Failed to set tenant SESSION_CONTEXT: {errorMessage}")]
    public static partial IGenericMessage TenantContextSetFailed(ILogger<T> logger, string errorMessage);



    // ═══════════════════════════════════════════════════════════════════════════
    // Transaction Events (5231-5235)
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Traces when a transaction is started on a pooled connection.
    /// </summary>
    [MessageLogging(EventId = 11028, Level = LogLevel.Trace, Message = "Transaction started on connection '{connectionName}'")]
    public static partial IGenericMessage TransactionStarted(ILogger<T> logger, string connectionName);

    /// <summary>
    /// Traces when a transaction is committed.
    /// </summary>
    [MessageLogging(EventId = 11029, Level = LogLevel.Trace, Message = "Transaction committed on connection '{connectionName}'")]
    public static partial IGenericMessage TransactionCommitted(ILogger<T> logger, string connectionName);

    /// <summary>
    /// Traces when a transaction is rolled back.
    /// </summary>
    [MessageLogging(EventId = 11030, Level = LogLevel.Trace, Message = "Transaction rolled back on connection '{connectionName}'")]
    public static partial IGenericMessage TransactionRolledBack(ILogger<T> logger, string connectionName);

    /// <summary>
    /// Logs when starting a transaction fails.
    /// </summary>
    [MessageLogging(EventId = 71019, Level = LogLevel.Error, Message = "Failed to start transaction on connection '{connectionName}': {errorMessage}")]
    public static partial IGenericMessage TransactionStartFailed(ILogger<T> logger, string connectionName, string errorMessage);

    /// <summary>
    /// Logs when committing a transaction fails.
    /// </summary>
    [MessageLogging(EventId = 71020, Level = LogLevel.Error, Message = "Failed to commit transaction on connection '{connectionName}': {errorMessage}")]
    public static partial IGenericMessage TransactionCommitFailed(ILogger<T> logger, string connectionName, string errorMessage);

    /// <summary>
    /// Logs when rolling back a transaction fails.
    /// </summary>
    [MessageLogging(EventId = 71021, Level = LogLevel.Error, Message = "Failed to roll back transaction on connection '{connectionName}': {errorMessage}")]
    public static partial IGenericMessage TransactionRollbackFailed(ILogger<T> logger, string connectionName, string errorMessage);

    /// <summary>
    /// Logs when the implicit rollback during dispose encounters an exception that is safely ignored.
    /// This occurs when the transaction is already in a terminal state (committed, rolled back, or
    /// the connection was broken) — SQL Server will have cleaned up on its end.
    /// </summary>
    [MessageLogging(EventId = 11031, Level = LogLevel.Debug, Message = "Implicit rollback on dispose ignored for connection '{connectionName}': {errorMessage}")]
    public static partial IGenericMessage TransactionDisposeRollbackIgnored(ILogger<T> logger, Exception ex, string connectionName, string errorMessage);

    // ═══════════════════════════════════════════════════════════════════════════
    // Health Probe Events (ISupportsHealthProbe)
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Traces entry into the MsSqlConnection.Probe method.
    /// </summary>
    [MessageLogging(EventId = 11032, Level = LogLevel.Trace, Message = "Entering MsSqlConnection.Probe for connection '{connectionName}'")]
    public static partial IGenericMessage TraceProbeEntry(ILogger<T> logger, string connectionName);

    /// <summary>
    /// Logs when a health probe (SELECT 1) succeeds.
    /// </summary>
    [MessageLogging(EventId = 11033, Level = LogLevel.Debug, Message = "Health probe succeeded for connection '{connectionName}'")]
    public static partial IGenericMessage ProbeSucceeded(ILogger<T> logger, string connectionName);

    /// <summary>
    /// Logs when a command cannot carry the session context in its own batch: it uses the parameter-name
    /// prefix reserved for the context, or it is not a plain-text command.
    /// </summary>
    // Why 20001: the catalog's InvalidInput. The command handed to the connection is the bad input; this
    // is not a database failure, and nothing was sent.
    [MessageLogging(EventId = 20001, Level = LogLevel.Error, Message = "Input '{name}' is invalid: {reason}", TypeCode = new[] { 'M', 'S', 'S', 'Q', 'L', 'C', 'O', 'N', 'N', 'E', 'C', 'T', 'I', 'O', 'N' })]
    public static partial IGenericMessage SessionContextInputInvalid(ILogger<T> logger, string name, string reason);

    /// <summary>Logs a session context batch asked to run under a timeout below one second (FDW-4904); zero would mean "no timeout", so nothing is sent.</summary>
    [MessageLogging(EventId = 61006, Level = LogLevel.Error,
        Message = "The session context batch was given a timeout of {timeoutSeconds} seconds; it must be at least one second")]
    public static partial IGenericMessage SessionContextTimeoutNotPositive(ILogger<T> logger, int timeoutSeconds);
}
