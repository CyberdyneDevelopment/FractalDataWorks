using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.PostgreSql.Logging;

/// <summary>
/// MessageLogging for PostgreSQL schema discovery operations.
/// EventId range: 8800-8849 (Schema Discovery - PostgreSQL specific)
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("PGSQL")]
public static partial class PostgreSqlSchemaDiscoveryLog<T>
{
    /// <summary>
    /// Logs when schema discovery starts for a database.
    /// </summary>
    [MessageLogging(
        EventId = 11016,
        Level = LogLevel.Information,
        Message = "Starting PostgreSQL schema discovery for database '{databaseName}'",
        TypeCode = new[] { 'P', 'G', 'S', 'Q', 'L', 'D', 'I', 'S', 'C', 'O', 'V', 'E', 'R', 'Y' })]
    public static partial IGenericMessage SchemaDiscoveryStarted(ILogger<T> logger, string databaseName);

    /// <summary>
    /// Logs when schemas have been discovered.
    /// </summary>
    [MessageLogging(
        EventId = 11017,
        Level = LogLevel.Information,
        Message = "Discovered {schemaCount} PostgreSQL schemas",
        TypeCode = new[] { 'P', 'G', 'S', 'Q', 'L', 'D', 'I', 'S', 'C', 'O', 'V', 'E', 'R', 'Y' })]
    public static partial IGenericMessage SchemasDiscovered(ILogger<T> logger, int schemaCount);

    /// <summary>
    /// Logs when a container (table/view) is discovered.
    /// </summary>
    [MessageLogging(
        EventId = 11018,
        Level = LogLevel.Debug,
        Message = "Discovered PostgreSQL {containerType} '{schemaName}.{objectName}' with {fieldCount} fields",
        TypeCode = new[] { 'P', 'G', 'S', 'Q', 'L', 'D', 'I', 'S', 'C', 'O', 'V', 'E', 'R', 'Y' })]
    public static partial IGenericMessage ContainerDiscovered(ILogger<T> logger, string containerType, string schemaName, string objectName, int fieldCount);

    /// <summary>
    /// Logs when schema discovery completes successfully.
    /// </summary>
    [MessageLogging(
        EventId = 11019,
        Level = LogLevel.Information,
        Message = "PostgreSQL schema discovery completed: {pathCount} paths, {containerCount} containers, {fieldCount} fields",
        TypeCode = new[] { 'P', 'G', 'S', 'Q', 'L', 'D', 'I', 'S', 'C', 'O', 'V', 'E', 'R', 'Y' })]
    public static partial IGenericMessage SchemaDiscoveryCompleted(ILogger<T> logger, int pathCount, int containerCount, int fieldCount);

    /// <summary>
    /// Logs when schema discovery fails.
    /// </summary>
    [MessageLogging(
        EventId = 71004,
        Level = LogLevel.Error,
        Message = "PostgreSQL schema discovery failed: {errorMessage}",
        TypeCode = new[] { 'P', 'G', 'S', 'Q', 'L', 'D', 'I', 'S', 'C', 'O', 'V', 'E', 'R', 'Y' })]
    public static partial IGenericMessage SchemaDiscoveryFailed(ILogger<T> logger, string errorMessage);

    /// <summary>
    /// Logs when connection fails during discovery.
    /// </summary>
    [MessageLogging(
        EventId = 71005,
        Level = LogLevel.Error,
        Message = "PostgreSQL connection failed during discovery: {errorMessage}",
        TypeCode = new[] { 'P', 'G', 'S', 'Q', 'L', 'D', 'I', 'S', 'C', 'O', 'V', 'E', 'R', 'Y' })]
    public static partial IGenericMessage ConnectionFailed(ILogger<T> logger, string errorMessage);

    /// <summary>
    /// Logs when a container is not found.
    /// </summary>
    [MessageLogging(
        EventId = 31002,
        Level = LogLevel.Warning,
        Message = "PostgreSQL container '{schemaName}.{objectName}' not found in database")]
    public static partial IGenericMessage ContainerNotFound(ILogger<T> logger, string schemaName, string objectName);

    /// <summary>
    /// Logs when container discovery starts.
    /// </summary>
    [MessageLogging(
        EventId = 11020,
        Level = LogLevel.Debug,
        Message = "Starting PostgreSQL container discovery for '{schemaName}.{objectName}'",
        TypeCode = new[] { 'P', 'G', 'S', 'Q', 'L', 'D', 'I', 'S', 'C', 'O', 'V', 'E', 'R', 'Y' })]
    public static partial IGenericMessage ContainerDiscoveryStarted(ILogger<T> logger, string schemaName, string objectName);

    /// <summary>
    /// Logs when container discovery fails.
    /// </summary>
    [MessageLogging(
        EventId = 71006,
        Level = LogLevel.Error,
        Message = "PostgreSQL container discovery failed for '{schemaName}.{objectName}': {errorMessage}",
        TypeCode = new[] { 'P', 'G', 'S', 'Q', 'L', 'D', 'I', 'S', 'C', 'O', 'V', 'E', 'R', 'Y' })]
    public static partial IGenericMessage ContainerDiscoveryFailed(ILogger<T> logger, string schemaName, string objectName, string errorMessage);

    /// <summary>
    /// Logs when containers are registered from discovery.
    /// </summary>
    [MessageLogging(
        EventId = 11021,
        Level = LogLevel.Information,
        Message = "Registered {containerCount} containers from PostgreSQL discovery for '{dataStoreName}'",
        TypeCode = new[] { 'P', 'G', 'S', 'Q', 'L', 'D', 'I', 'S', 'C', 'O', 'V', 'E', 'R', 'Y' })]
    public static partial IGenericMessage ContainersRegisteredFromDiscovery(ILogger<T> logger, int containerCount, string dataStoreName);

    /// <summary>
    /// Logs when DataStore is null.
    /// </summary>
    [MessageLogging(
        EventId = 21004,
        Level = LogLevel.Error,
        Message = "DataStore cannot be null for PostgreSQL discovery")]
    public static partial IGenericMessage DataStoreNull(ILogger<T> logger);

    /// <summary>
    /// Logs when schema name is null or empty.
    /// </summary>
    [MessageLogging(
        EventId = 21005,
        Level = LogLevel.Error,
        Message = "Schema name cannot be null or empty for PostgreSQL discovery")]
    public static partial IGenericMessage SchemaNameRequired(ILogger<T> logger);

    /// <summary>
    /// Logs when container name is null or empty.
    /// </summary>
    [MessageLogging(
        EventId = 21006,
        Level = LogLevel.Error,
        Message = "Container name cannot be null or empty for PostgreSQL discovery")]
    public static partial IGenericMessage ContainerNameRequired(ILogger<T> logger);

    /// <summary>
    /// Logs when store type is not supported.
    /// </summary>
    [MessageLogging(
        EventId = 61002,
        Level = LogLevel.Error,
        Message = "Store type '{storeType}' is not supported by PostgreSQL discoverer")]
    public static partial IGenericMessage StoreTypeNotSupported(ILogger<T> logger, string storeType);

    /// <summary>
    /// Logs when DataStore location is not set.
    /// </summary>
    [MessageLogging(
        EventId = 21007,
        Level = LogLevel.Error,
        Message = "DataStore location (connection name) is not set for PostgreSQL discovery")]
    public static partial IGenericMessage DataStoreLocationNotSet(ILogger<T> logger);

    /// <summary>
    /// Logs when the schema discoverer is not registered.
    /// </summary>
    [MessageLogging(
        EventId = 61003,
        Level = LogLevel.Error,
        Message = "[PostgreSql] Schema discoverer not registered - ensure IPostgreSqlSchemaDiscoverer is registered in DI")]
    public static partial IGenericMessage SchemaDiscovererNotRegistered(ILogger<T> logger);

    /// <summary>
    /// Logs when connection type mismatch occurs during DiscoverSchema.
    /// </summary>
    [MessageLogging(
        EventId = 21008,
        Level = LogLevel.Error,
        Message = "[PostgreSql] DiscoverSchema called with wrong connection type - expected PostgreSqlConnection")]
    public static partial IGenericMessage ConnectionTypeMismatch(ILogger<T> logger);

    /// <summary>
    /// Logs when discovery test fails.
    /// </summary>
    [MessageLogging(
        EventId = 71007,
        Level = LogLevel.Error,
        Message = "PostgreSQL discovery test failed: {errorMessage}")]
    public static partial IGenericMessage DiscoveryTestFailed(ILogger<T> logger, string errorMessage);

    /// <summary>
    /// Logs when foreign keys are discovered for a container.
    /// </summary>
    [MessageLogging(
        EventId = 11022,
        Level = LogLevel.Debug,
        Message = "Discovered {foreignKeyCount} foreign keys for PostgreSQL '{schemaName}.{objectName}'",
        TypeCode = new[] { 'P', 'G', 'S', 'Q', 'L', 'D', 'I', 'S', 'C', 'O', 'V', 'E', 'R', 'Y' })]
    public static partial IGenericMessage ForeignKeysDiscovered(ILogger<T> logger, int foreignKeyCount, string schemaName, string objectName);

    /// <summary>
    /// Logs when schema auto-discovery starts.
    /// </summary>
    [MessageLogging(
        EventId = 11023,
        Level = LogLevel.Information,
        Message = "Starting PostgreSQL schema auto-discovery for connection '{connectionName}'",
        TypeCode = new[] { 'P', 'G', 'S', 'Q', 'L', 'D', 'I', 'S', 'C', 'O', 'V', 'E', 'R', 'Y' })]
    public static partial IGenericMessage SchemaAutoDiscoveryStarted(ILogger<T> logger, string connectionName);

    /// <summary>
    /// Logs when schema auto-discovery completes successfully.
    /// </summary>
    [MessageLogging(
        EventId = 11024,
        Level = LogLevel.Information,
        Message = "PostgreSQL schema auto-discovery completed for connection '{connectionName}': {pathsDiscovered} paths, {containersDiscovered} containers, {fieldsDiscovered} fields")]
    public static partial IGenericMessage SchemaAutoDiscoveryCompleted(ILogger<T> logger, string connectionName, int pathsDiscovered, int containersDiscovered, int fieldsDiscovered);

    /// <summary>
    /// Logs when schema auto-discovery fails.
    /// </summary>
    [MessageLogging(
        EventId = 71008,
        Level = LogLevel.Error,
        Message = "PostgreSQL schema auto-discovery failed for connection '{connectionName}': {errorMessage}",
        TypeCode = new[] { 'P', 'G', 'S', 'Q', 'L', 'D', 'I', 'S', 'C', 'O', 'V', 'E', 'R', 'Y' })]
    public static partial IGenericMessage SchemaAutoDiscoveryFailed(ILogger<T> logger, string connectionName, string errorMessage);

    /// <summary>
    /// Logs a schema discovery exception.
    /// </summary>
    [MessageLogging(
        EventId = 71009,
        Level = LogLevel.Error,
        Message = "[PostgreSql] Schema discovery exception for connection '{connectionName}'",
        TypeCode = new[] { 'P', 'G', 'S', 'Q', 'L', 'D', 'I', 'S', 'C', 'O', 'V', 'E', 'R', 'Y' })]
    public static partial IGenericMessage SchemaDiscoveryException(ILogger<T> logger, Exception exception, string connectionName);

    // ── Keys of a discovery (FDW-6309) ─────────────────────────────────────────

    /// <summary>
    /// Logs a foreign key whose referenced container the discovery did not read.
    /// </summary>
    [MessageLogging(
        EventId = 41010,
        Level = LogLevel.Warning,
        Message = "Foreign key '{keyName}' of '{schemaName}.{tableName}' references '{referencedSchema}.{referencedTable}', which this discovery did not read (its schema is left out, or it is not a table). The key stays on its table, its columns are foreign key columns, and no relationship is drawn")]
    public static partial IGenericMessage ForeignKeyTargetNotDiscovered(ILogger<T> logger, string keyName, string schemaName, string tableName, string referencedSchema, string referencedTable);

    /// <summary>
    /// Logs a key that names a column its table does not have, which refuses the discovery.
    /// </summary>
    [MessageLogging(
        EventId = 91004,
        Level = LogLevel.Error,
        Message = "Key '{keyName}' of '{schemaName}.{tableName}' names column '{columnName}', which the discovery did not read for that table")]
    public static partial IGenericMessage KeyColumnNotFound(ILogger<T> logger, string keyName, string schemaName, string tableName, string columnName);

    // ── Container types of a discovery (FDW-6309, FDW-6387) ────────────────────

    /// <summary>
    /// Logs a container type word the PostgreSQL discoverer wrote that this connection type maps to no container type option.
    /// </summary>
    [MessageLogging(
        EventId = 31010,
        Level = LogLevel.Error,
        Message = "The discovery named a container of type '{containerTypeWord}', which PostgreSQL maps to no container type option (it maps Table and View)")]
    public static partial IGenericMessage ContainerTypeWordNotMapped(ILogger<T> logger, string containerTypeWord);

    /// <summary>
    /// Logs a container type option PostgreSQL discovery resolves that ContainerTypes does not hold.
    /// </summary>
    [MessageLogging(
        EventId = 31011,
        Level = LogLevel.Error,
        Message = "Container type option '{optionName}' is not registered in ContainerTypes, so a discovered PostgreSQL container cannot be given its type")]
    public static partial IGenericMessage ContainerTypeNotRegistered(ILogger<T> logger, string optionName);
}
