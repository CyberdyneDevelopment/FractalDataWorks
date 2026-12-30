using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Types.MsSql.Logging;

/// <summary>
/// MessageLogging for Types schema initialization operations.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("TYPES")]
public static partial class TypesSchemaLog<T>
{
    /// <summary>
    /// Logs when a connection string is not found, skipping initialization.
    /// </summary>
    [MessageLogging(
        EventId = 31000,
        Level = LogLevel.Warning,
        Message = "Connection string '{connectionStringName}' not found. Skipping types schema initialization")]
    public static partial IGenericMessage ConnectionStringNotFound(
        ILogger<T> logger,
        string connectionStringName);

    /// <summary>
    /// Logs when types schema initialization begins using a named connection string.
    /// </summary>
    [MessageLogging(
        EventId = 11000,
        Level = LogLevel.Trace,
        Message = "Initializing types schema using connection string '{connectionStringName}'")]
    public static partial IGenericMessage InitializingWithConnectionString(
        ILogger<T> logger,
        string connectionStringName);

    /// <summary>
    /// Logs when types schema initialization begins using a direct connection string.
    /// </summary>
    [MessageLogging(
        EventId = 11001,
        Level = LogLevel.Trace,
        Message = "Initializing types schema")]
    public static partial IGenericMessage Initializing(
        ILogger<T> logger);

    /// <summary>
    /// Logs when types schema deployment fails.
    /// </summary>
    [MessageLogging(
        EventId = 71005,
        Level = LogLevel.Error,
        Message = "Failed to ensure types schema: {messages}")]
    public static partial IGenericMessage SchemaDeploymentFailed(
        ILogger<T> logger,
        string messages);

    /// <summary>
    /// Logs when the types schema is about to be created where it is missing.
    /// </summary>
    [MessageLogging(
        EventId = 11002,
        Level = LogLevel.Information,
        Message = "Ensuring types schema exists in database")]
    public static partial IGenericMessage EnsuringSchema(
        ILogger<T> logger);

    /// <summary>
    /// Logs when the types schema and its tables are in the database.
    /// </summary>
    [MessageLogging(
        EventId = 11003,
        Level = LogLevel.Information,
        Message = "Types schema initialization complete")]
    public static partial IGenericMessage SchemaEnsured(
        ILogger<T> logger);

    /// <summary>
    /// Logs when the DDL embedded in this assembly cannot be read.
    /// </summary>
    [MessageLogging(
        EventId = 31002,
        Level = LogLevel.Error,
        Message = "Failed to load embedded DDL resource")]
    public static partial IGenericMessage DdlNotLoaded(
        ILogger<T> logger);

    /// <summary>
    /// Logs when SQL Server refuses a statement of the types schema.
    /// </summary>
    [MessageLogging(
        EventId = 71006,
        Level = LogLevel.Error,
        Message = "SQL error ensuring types schema: {errorMessage}")]
    public static partial IGenericMessage SchemaStatementFailed(
        ILogger<T> logger,
        Exception exception,
        string errorMessage);

    /// <summary>
    /// Logs when creating the types schema fails for a reason that is not a SQL error.
    /// </summary>
    [MessageLogging(
        EventId = 91000,
        Level = LogLevel.Error,
        Message = "Unexpected error ensuring types schema: {errorMessage}")]
    public static partial IGenericMessage SchemaInitializationFailed(
        ILogger<T> logger,
        Exception exception,
        string errorMessage);
}
