using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.MsSql.Logging;

/// <summary>
/// Message logging for MsSql data command translators.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("MSSQL")]
public static partial class MsSqlTranslatorLog<T>
{
    /// <summary>
    /// Logs when a translator receives an invalid command type.
    /// </summary>
    [MessageLogging(
        EventId = 91000,
        Level = LogLevel.Error,
        Message = "Translator '{translatorName}' expected {expectedType} but received {actualType}")]
    public static partial IGenericMessage InvalidCommandType(
        ILogger<T> logger,
        string translatorName,
        string expectedType,
        string actualType);

    /// <summary>
    /// Logs when a container has no declared fields and no projection — the translator
    /// refuses to emit <c>SELECT *</c>.
    /// </summary>
    [MessageLogging(
        EventId = 21000,
        Level = LogLevel.Error,
        Message = "Cannot translate query for container '{containerName}': no declared fields and no projection. SELECT * is not permitted.")]
    public static partial IGenericMessage NoFieldsToProject(
        ILogger<T> logger,
        string containerName);

    /// <summary>
    /// Logs when the container passed to an MsSql translator does not implement IDataContainer.
    /// MsSql translators require structured key/field metadata only available on IDataContainer.
    /// </summary>
    [MessageLogging(
        EventId = 21001,
        Level = LogLevel.Error,
        Message = "MsSql translator cannot operate on container '{containerName}': container does not implement IDataContainer. Only structured data containers (MsSqlDataContainer) are valid for MsSql translators.",
        TypeCode = new[] { 'M', 'S', 'S', 'Q', 'L', 'T', 'R', 'A', 'N', 'S', 'L', 'A', 'T', 'O', 'R' })]
    public static partial IGenericMessage ContainerNotDataContainer(
        ILogger<T> logger,
        string containerName);

    /// <summary>Logs the SELECT shape a query is translated to.</summary>
    [MessageLogging(
        EventId = 12075,
        Level = LogLevel.Trace,
        Message = "Translating query on container '{containerName}' as {shape} ({joinCount} join(s))")]
    public static partial IGenericMessage TranslatingQuery(
        ILogger<T> logger,
        string containerName,
        string shape,
        int joinCount);

    /// <summary>Logged when a query asks for aggregation and JOINs together, which this translator does not build.</summary>
    [MessageLogging(
        EventId = 21002,
        Level = LogLevel.Error,
        Message = "Query on container '{containerName}' combines aggregation with {joinCount} join(s); the MsSql query translator builds an aggregate over one container only")]
    public static partial IGenericMessage AggregationWithJoins(
        ILogger<T> logger,
        string containerName,
        int joinCount);

    /// <summary>Logged when a query is translated with no container to read.</summary>
    [MessageLogging(
        EventId = 21003,
        Level = LogLevel.Error,
        Message = "Query translation was handed no container, so there is no table to read")]
    public static partial IGenericMessage QueryContainerNull(ILogger<T> logger);

    /// <summary>Logged when a query's container is not on a database path.</summary>
    [MessageLogging(
        EventId = 21004,
        Level = LogLevel.Error,
        Message = "Query on container '{containerName}' cannot be translated to SQL: its path is a {pathType}, not a database path")]
    public static partial IGenericMessage QueryPathNotDatabase(
        ILogger<T> logger,
        string containerName,
        string pathType);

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

    /// <summary>Logs that a query's join target is not declared exactly once among the containers of its store, and which paths hold the name (FDW-8880).</summary>
    [MessageLogging(
        EventId = 21030,
        Level = LogLevel.Error,
        Message = "Query on container '{containerName}' joins container '{target}', which data store '{store}' holds in the paths [{paths}]; a join names its target once, so the name must be held in one path",
        ClientMessage = "The query on '{containerName}' joins '{target}', which the data store holds in the paths [{paths}]: a join names its target once, so the name must be held in one path",
        TypeCode = new[] { 'M', 'S', 'S', 'Q', 'L', 'T', 'R', 'A', 'N', 'S', 'L', 'A', 'T', 'O', 'R' })]
    public static partial IGenericMessage JoinTargetNotDeclaredOnce(
        ILogger<T> logger,
        string containerName,
        string target,
        string store,
        string paths);

    /// <summary>Logs that a query's join target is not in a database path (FDW-8880).</summary>
    [MessageLogging(
        EventId = 21031,
        Level = LogLevel.Error,
        Message = "Query on container '{containerName}' joins container '{target}', which is not in a database path",
        ClientMessage = "The query on '{containerName}' joins '{target}', which is not in a database path")]
    public static partial IGenericMessage JoinTargetNotDatabasePath(
        ILogger<T> logger,
        string containerName,
        string target);

    /// <summary>Logged when a query pages its rows with no ordering and its container declares no primary key to order by (FDW-3454).</summary>
    [MessageLogging(
        EventId = 21020,
        Level = LogLevel.Error,
        Message = "Query on container '{containerName}' pages its rows with no ordering, and the container declares no primary key to order them by; state an ordering",
        ClientMessage = "The query on '{containerName}' pages its rows with no ordering, and '{containerName}' declares no primary key to order them by; state an ordering")]
    public static partial IGenericMessage PagedQueryHasNoOrder(
        ILogger<T> logger,
        string containerName);

    /// <summary>Logged when building the SQL for a query throws.</summary>
    [MessageLogging(
        EventId = 91006,
        Level = LogLevel.Critical,
        Message = "Translating the query on container '{containerName}' threw: {reason}")]
    public static partial IGenericMessage QueryTranslationThrew(
        ILogger<T> logger,
        System.Exception exception,
        string containerName,
        string reason);
}
