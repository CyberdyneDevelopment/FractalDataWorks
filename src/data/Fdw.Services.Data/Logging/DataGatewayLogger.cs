using Microsoft.Extensions.Logging;
using Fdw.Messages;
using Fdw.MessageLogging;

namespace Fdw.Services.Data.Logging;

/// <summary>
/// Static logger class for DataGateway operations using MessageLogging infrastructure.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATA")]
public static partial class DataGatewayLogger<T>
{
    /// <summary>
    /// The reason given when the data set provider answers success with no data set (FDW-3170). Row-level security hides a row from a caller
    /// that is not admitted to its tenant, so the provider cannot tell a data set that does not exist from one that another tenant owns, and the
    /// reason says both rather than only "not found".
    /// </summary>
    public const string DataSetNotVisibleReason = "no data set of that name is visible to the tenant this caller acts in: it does not exist, or another tenant owns it";

    /// <summary>
    /// Logs when a data command is being routed to a connection.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="commandType">The type of command being routed.</param>
    /// <param name="connectionName">The name of the connection.</param>
    /// <returns>A generic message containing the log information.</returns>
    [MessageLogging(
        EventId = 11031,
        Level = LogLevel.Debug,
        Message = "Routing data command {commandType} to connection {connectionName}")]
    public static partial IGenericMessage RoutingCommand(ILogger<T> logger, string commandType, string connectionName);

    /// <summary>
    /// Logs when retrieving a data connection fails with the underlying reason.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="connectionName">The name of the connection that failed.</param>
    /// <param name="reason">The underlying reason for the failure.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 71006,
        Level = LogLevel.Error,
        Message = "Failed to get data connection '{connectionName}': {reason}")]
    public static partial IGenericMessage ConnectionRetrievalFailed(ILogger<T> logger, string connectionName, string reason);

    /// <summary>
    /// Logs when starting to execute a container command.
    /// </summary>
    [MessageLogging(
        EventId = 11032,
        Level = LogLevel.Debug,
        Message = "Executing {commandType} on container '{containerName}' via connection '{connectionName}'")]
    public static partial IGenericMessage ExecutingContainerCommand(
        ILogger<T> logger,
        string commandType,
        string containerName,
        string connectionName);

    /// <summary>
    /// Logs successful completion of a container command.
    /// </summary>
    [MessageLogging(
        EventId = 11033,
        Level = LogLevel.Debug,
        Message = "Container command completed on '{containerName}' in {durationMs}ms")]
    public static partial IGenericMessage ContainerCommandCompleted(
        ILogger<T> logger,
        string containerName,
        double durationMs);

    /// <summary>
    /// Logs when a container command fails.
    /// </summary>
    [MessageLogging(
        EventId = 71007,
        Level = LogLevel.Error,
        Message = "Container command failed on '{containerName}': {reason}")]
    public static partial IGenericMessage ContainerCommandFailed(
        ILogger<T> logger,
        string containerName,
        string reason);

    /// <summary>
    /// Logs when a source container cannot be built from configuration.
    /// </summary>
    [MessageLogging(
        EventId = 61007,
        Level = LogLevel.Error,
        Message = "Cannot build container from source '{sourceName}': no SQL table or path configured")]
    public static partial IGenericMessage SourceContainerBuildFailed(
        ILogger<T> logger,
        string sourceName);

    /// <summary>
    /// Logs when routing command to a dataset instead of a container.
    /// </summary>
    [MessageLogging(
        EventId = 11330,
        Level = LogLevel.Information,
        Message = "Routing command to dataset '{dataSetName}'")]
    public static partial IGenericMessage RoutingToDataSet(ILogger<T> logger, string dataSetName);

    /// <summary>
    /// Logs when executing a simple (single-source) dataset.
    /// </summary>
    [MessageLogging(
        EventId = 11331,
        Level = LogLevel.Information,
        Message = "Executing simple dataset '{dataSetName}'")]
    public static partial IGenericMessage ExecutingSimpleDataSet(ILogger<T> logger, string dataSetName);

    /// <summary>
    /// Logs when executing a multi-source dataset (same connection, union across sources).
    /// </summary>
    [MessageLogging(
        EventId = 11332,
        Level = LogLevel.Information,
        Message = "Executing multi-source dataset '{dataSetName}' with {sourceCount} sources")]
    public static partial IGenericMessage ExecutingMultiSourceDataSet(ILogger<T> logger, string dataSetName, int sourceCount);

    /// <summary>
    /// Logs when executing a distributed dataset (multiple connections).
    /// </summary>
    [MessageLogging(
        EventId = 11333,
        Level = LogLevel.Information,
        Message = "Executing distributed dataset '{dataSetName}' across {sourceCount} sources and {connectionCount} connections")]
    public static partial IGenericMessage ExecutingDistributedDataSet(ILogger<T> logger, string dataSetName, int sourceCount, int connectionCount);

    /// <summary>
    /// Logs completion of simple dataset execution.
    /// </summary>
    [MessageLogging(
        EventId = 11334,
        Level = LogLevel.Information,
        Message = "Simple dataset '{dataSetName}' executed in {executionTimeMs}ms")]
    public static partial IGenericMessage SimpleDataSetExecuted(ILogger<T> logger, string dataSetName, double executionTimeMs);

    /// <summary>
    /// Logs when a multi-source dataset falls back to distributed execution.
    /// </summary>
    [MessageLogging(
        EventId = 11335,
        Level = LogLevel.Warning,
        Message = "Multi-source dataset '{dataSetName}' on connection '{connectionName}' falling back to distributed execution (native JOIN not implemented)")]
    public static partial IGenericMessage MultiSourceDataSetFallingBackToDistributed(ILogger<T> logger, string dataSetName, string connectionName);

    /// <summary>
    /// Logs when executing a compound (single-store pushed-down JOIN) dataset.
    /// </summary>
    [MessageLogging(
        EventId = 11336,
        Level = LogLevel.Information,
        Message = "Executing compound dataset '{dataSetName}' with {sourceCount} sources (pushed-down join)")]
    public static partial IGenericMessage ExecutingCompoundDataSet(ILogger<T> logger, string dataSetName, int sourceCount);

    /// <summary>
    /// Logs when a requested container was not found in configuration.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="containerName">The name of the container that was not found.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 31005,
        Level = LogLevel.Error,
        Message = "Container '{containerName}' not found in configuration")]
    public static partial IGenericMessage ContainerNotFound(ILogger<T> logger, string containerName);

    /// <summary>
    /// Logs when container resolution cannot run because no IDataStoreProvider was wired at
    /// construction (bootstrap/test path). This is a fail-loud path — never a silent skip.
    /// </summary>
    /// <param name="logger">The logger instance.</param>
    /// <returns>A generic message containing the error information.</returns>
    [MessageLogging(
        EventId = 61052,
        Level = LogLevel.Error,
        Message = "Container resolution cannot run: no IDataStoreProvider is available on this DataGatewayService instance")]
    public static partial IGenericMessage DataStoreProviderUnavailable(ILogger<T> logger);

    /// <summary>
    /// Logs when applying calculated fields to dataset results.
    /// </summary>
    [MessageLogging(
        EventId = 11034,
        Level = LogLevel.Debug,
        Message = "Applying {calculatedFieldCount} calculated fields to dataset {dataSetName}")]
    public static partial IGenericMessage ApplyingCalculatedFields(
        ILogger<T> logger,
        int calculatedFieldCount,
        string dataSetName);

    /// <summary>
    /// Logs successful calculated field application.
    /// </summary>
    [MessageLogging(
        EventId = 11035,
        Level = LogLevel.Debug,
        Message = "Applied calculated fields to {rowCount} rows in {elapsedMs}ms")]
    public static partial IGenericMessage CalculatedFieldsApplied(
        ILogger<T> logger,
        int rowCount,
        double elapsedMs);

    /// <summary>
    /// Logs when calculated field execution fails for a specific field.
    /// </summary>
    [MessageLogging(
        EventId = 91003,
        Level = LogLevel.Error,
        Message = "Failed to calculate field {fieldName} in dataset {dataSetName}: {errorMessage}",
        TypeCode = new[] { 'D', 'A', 'T', 'A', 'G', 'A', 'T', 'E', 'W', 'A', 'Y' })]
    public static partial IGenericMessage CalculatedFieldFailed(
        ILogger<T> logger,
        string fieldName,
        string dataSetName,
        string errorMessage);

    /// <summary>
    /// Logs when type conversion fails for calculated results.
    /// </summary>
    [MessageLogging(
        EventId = 91004,
        Level = LogLevel.Error,
        Message = "Cannot convert calculated results to type {typeName}. For DataSets with calculated fields, query as IEnumerable<Dictionary<string, object?>> or IEnumerable<object>")]
    public static partial IGenericMessage CalculatedResultConversionFailed(
        ILogger<T> logger,
        string typeName);

    // Dataset error logging (1024-1035)

    /// <summary>
    /// Logs when a dataset is not found.
    /// </summary>
    [MessageLogging(
        EventId = 31006,
        Level = LogLevel.Error,
        Message = "Dataset '{dataSetName}' not found: {reason}")]
    public static partial IGenericMessage DataSetNotFound(
        ILogger<T> logger,
        string dataSetName,
        string reason);

    /// <summary>
    /// Logs when dataset validation fails.
    /// </summary>
    [MessageLogging(
        EventId = 21000,
        Level = LogLevel.Error,
        Message = "Dataset '{dataSetName}' validation failed: {reason}")]
    public static partial IGenericMessage DataSetValidationFailed(
        ILogger<T> logger,
        string dataSetName,
        string reason);

    /// <summary>
    /// Logs when source resolution fails for a dataset.
    /// </summary>
    [MessageLogging(
        EventId = 91005,
        Level = LogLevel.Error,
        Message = "Failed to resolve sources for dataset '{dataSetName}': {reason}")]
    public static partial IGenericMessage SourceResolutionFailed(
        ILogger<T> logger,
        string dataSetName,
        string reason);

    /// <summary>
    /// Logs when a dataset has no sources configured.
    /// </summary>
    [MessageLogging(
        EventId = 21006,
        Level = LogLevel.Error,
        Message = "Dataset '{dataSetName}' has no sources configured")]
    public static partial IGenericMessage DataSetNoSources(
        ILogger<T> logger,
        string dataSetName);

    /// <summary>
    /// Logs when filter translation fails.
    /// </summary>
    [MessageLogging(
        EventId = 91006,
        Level = LogLevel.Error,
        Message = "Filter translation failed for source '{sourceName}': {reason}")]
    public static partial IGenericMessage FilterTranslationFailed(
        ILogger<T> logger,
        string sourceName,
        string reason);

    /// <summary>
    /// Logs when filter decomposition fails.
    /// </summary>
    [MessageLogging(
        EventId = 90002,
        Level = LogLevel.Error,
        Message = "Filter decomposition failed for dataset '{dataSetName}': {reason}")]
    public static partial IGenericMessage FilterDecompositionFailed(
        ILogger<T> logger,
        string dataSetName,
        string reason);

    /// <summary>
    /// Logs when one or more source queries fail in federated execution.
    /// </summary>
    [MessageLogging(
        EventId = 71008,
        Level = LogLevel.Error,
        Message = "Source query failures in dataset '{dataSetName}': {errors}")]
    public static partial IGenericMessage SourceQueryFailures(
        ILogger<T> logger,
        string dataSetName,
        string errors);

    /// <summary>
    /// Logs that a Compound union is refused because one of its sources carries a transformation chain (FDW-6946): the store stacks the
    /// sources' rows in one statement, so a row no longer says which source it came from, and a source's chain cannot be run on its rows
    /// alone. Refused, never run on every source's rows and never dropped.
    /// </summary>
    [MessageLogging(
        EventId = 21206,
        Level = LogLevel.Warning,
        Message = "Compound union data set '{dataSetName}' is refused: its source '{sourceName}' carries a transformation chain, which a union read in one statement cannot run on that source's rows alone",
        ClientMessage = "Data set '{dataSetName}' stacks its sources in one query, and its source '{sourceName}' carries a transformation chain, which that query cannot run on that source's rows alone")]
    public static partial IGenericMessage CompoundUnionChainNotRun(
        ILogger<T> logger,
        string dataSetName,
        string sourceName);

    /// <summary>Logs that a data set states a federation option its strategy does not have (FDW-6901): refused, never ignored.</summary>
    [MessageLogging(
        EventId = 21207,
        Level = LogLevel.Warning,
        Message = "Data set '{dataSetName}' states federation option '{option}', which strategy '{strategy}' does not have; its options are {options}",
        ClientMessage = "Data set '{dataSetName}' states federation option '{option}', which strategy '{strategy}' does not have; its options are {options}")]
    public static partial IGenericMessage FederationOptionUnknown(
        ILogger<T> logger,
        string dataSetName,
        string option,
        string strategy,
        string options);

    /// <summary>Logs that a data set's federation option value does not parse as the option's type (FDW-6901): refused, never read as another value.</summary>
    [MessageLogging(
        EventId = 21208,
        Level = LogLevel.Warning,
        Message = "Data set '{dataSetName}' states '{value}' for federation option '{option}', which is not {expected}",
        ClientMessage = "Data set '{dataSetName}' states '{value}' for federation option '{option}', which is not {expected}")]
    public static partial IGenericMessage FederationOptionInvalid(
        ILogger<T> logger,
        string dataSetName,
        string option,
        string value,
        string expected);

    /// <summary>Logs that a federation setting the host's configuration states cannot be used (FDW-6901): registration is refused, the value never skipped.</summary>
    [MessageLogging(
        EventId = 21209,
        Level = LogLevel.Error,
        Message = "Configuration key '{key}' states '{value}', which is not {expected}; the data services are not registered",
        ClientMessage = "Configuration key '{key}' states '{value}', which is not {expected}")]
    public static partial IGenericMessage FederationSettingInvalid(
        ILogger<T> logger,
        string key,
        string value,
        string expected);

    /// <summary>
    /// Logs that a read of a Compound data set names a field none of its sources owns (FDW-4991): its joined query qualifies every field
    /// with the container of the source that holds it, and one no source holds would reach no column.
    /// </summary>
    [MessageLogging(
        EventId = 21200,
        Level = LogLevel.Warning,
        Message = "A read of Compound data set '{dataSetName}' names field '{fieldName}', which none of its sources holds",
        ClientMessage = "Field '{fieldName}' is not a field of data set '{dataSetName}'")]
    public static partial IGenericMessage CompoundFieldNotOwned(
        ILogger<T> logger,
        string dataSetName,
        string fieldName);

    /// <summary>
    /// Logs that a read of a Federated data set names a field its joined rows do not carry (FDW-5049): neither a stored field of the data
    /// set nor a logical name one of its sources maps. Such a condition used to be dropped, so the read answered rows it excludes.
    /// </summary>
    [MessageLogging(
        EventId = 21202,
        Level = LogLevel.Warning,
        Message = "A read of Federated data set '{dataSetName}' filters on field '{fieldName}', which none of its fields or source mappings carries",
        ClientMessage = "Field '{fieldName}' is not a field of data set '{dataSetName}'")]
    public static partial IGenericMessage FederatedFieldNotCarried(
        ILogger<T> logger,
        string dataSetName,
        string fieldName);

    /// <summary>
    /// Logs that a page of a Compound data set is refused because one of its key fields is held by a source an outer join may leave
    /// without a row (FDW-5024): that key can be NULL, so a page cut by it repeats or skips rows.
    /// </summary>
    [MessageLogging(
        EventId = 21201,
        Level = LogLevel.Warning,
        Message = "A page of Compound data set '{dataSetName}' is refused: key field '{fieldName}' comes from a source an outer join may leave without a row",
        ClientMessage = "Data set '{dataSetName}' cannot be read a page at a time: its key field '{fieldName}' comes from a source an outer join may leave empty, so it can be null; key it on fields every joined row has")]
    public static partial IGenericMessage CompoundKeyOnOptionalSide(
        ILogger<T> logger,
        string dataSetName,
        string fieldName);

    /// <summary>
    /// Logs that a write through a data set with its own filters is refused because it cannot be narrowed to them (FDW-5069): a bulk
    /// update or delete, or an upsert, chooses its rows inside the connection, so it could touch rows outside the data set.
    /// </summary>
    [MessageLogging(
        EventId = 21203,
        Level = LogLevel.Warning,
        Message = "A {commandType} through data set '{dataSetName}' is refused: the data set has its own filters, and a {commandType} cannot be narrowed to them",
        ClientMessage = "Data set '{dataSetName}' has its own filters, so a {commandType} through it is refused: it cannot be limited to the rows the data set holds; write row by row or through its source")]
    public static partial IGenericMessage FilteredDataSetWriteNotScopable(
        ILogger<T> logger,
        string dataSetName,
        string commandType);

    /// <summary>Logs that an insert through a data set is refused because one of its rows is outside the data set's own filters (FDW-5069).</summary>
    [MessageLogging(
        EventId = 21204,
        Level = LogLevel.Warning,
        Message = "An insert through data set '{dataSetName}' is refused: row {rowIndex} is outside the data set's own filters",
        ClientMessage = "Row {rowIndex} is outside data set '{dataSetName}': it does not satisfy the data set's own filters, so it is not inserted through it")]
    public static partial IGenericMessage FilteredDataSetInsertRowOutsideFilter(
        ILogger<T> logger,
        string dataSetName,
        int rowIndex);

    /// <summary>Logs that an insert through a filtered data set is refused because one of its rows cannot be read as values to check (FDW-5069).</summary>
    [MessageLogging(
        EventId = 21205,
        Level = LogLevel.Warning,
        Message = "An insert through data set '{dataSetName}' is refused: row {rowIndex} cannot be read to check it against the data set's own filters: {reason}",
        ClientMessage = "Row {rowIndex} could not be checked against the own filters of data set '{dataSetName}': {reason}")]
    public static partial IGenericMessage FilteredDataSetInsertRowUnreadable(
        ILogger<T> logger,
        string dataSetName,
        int rowIndex,
        string reason);

    /// <summary>
    /// Logs when a join references an unknown source.
    /// </summary>
    [MessageLogging(
        EventId = 31007,
        Level = LogLevel.Error,
        Message = "Join in dataset '{dataSetName}' references unknown source '{sourceName}'")]
    public static partial IGenericMessage JoinSourceNotFound(
        ILogger<T> logger,
        string dataSetName,
        string sourceName);

    /// <summary>
    /// Logs when a join names a field its source does not have under the data set's names (FDW-3629).
    /// </summary>
    [MessageLogging(
        EventId = 31070,
        Level = LogLevel.Error,
        Message = "Join in dataset '{dataSetName}' names the field '{fieldName}' on source '{sourceName}', which the source does not have; map it in the source's field mappings or join on a field it has")]
    public static partial IGenericMessage JoinFieldNotFound(
        ILogger<T> logger,
        string dataSetName,
        string sourceName,
        string fieldName);

    /// <summary>
    /// Logs when federated dataset execution fails with an exception.
    /// </summary>
    [MessageLogging(
        EventId = 91007,
        Level = LogLevel.Error,
        Message = "Federated dataset '{dataSetName}' execution failed")]
    public static partial IGenericMessage FederatedExecutionException(
        ILogger<T> logger,
        Exception exception,
        string dataSetName);

    /// <summary>
    /// Logs when a source has no container configured.
    /// </summary>
    [MessageLogging(
        EventId = 41001,
        Level = LogLevel.Error,
        Message = "Source '{sourceName}' in dataset '{dataSetName}' has no container configured")]
    public static partial IGenericMessage SourceNoContainer(
        ILogger<T> logger,
        string sourceName,
        string dataSetName);

    /// <summary>
    /// Logs federated dataset execution completion with metrics.
    /// </summary>
    [MessageLogging(
        EventId = 11036,
        Level = LogLevel.Information,
        Message = "Federated dataset '{dataSetName}' completed: {recordCount} records in {totalMs}ms (query: {queryMs}ms, join: {joinMs}ms)")]
    public static partial IGenericMessage FederatedExecutionCompleted(
        ILogger<T> logger,
        string dataSetName,
        int recordCount,
        double totalMs,
        double queryMs,
        double joinMs);

    /// <summary>
    /// Logs the options a Federated read resolved for its strategy (FDW-6901): whether it reads its sources in parallel, how many at once, and whether
    /// in their Priority order. Each comes from the data set, else the FDW-level settings, else the strategy's own declared value.
    /// </summary>
    [MessageLogging(
        EventId = 11049,
        Level = LogLevel.Trace,
        Message = "Data set '{dataSetName}' reads under strategy '{strategy}': in parallel {readsInParallel}, at most {maxParallelReads} at once, in Priority order {ordersSources}")]
    public static partial IGenericMessage FederationOptionsResolved(
        ILogger<T> logger,
        string dataSetName,
        string strategy,
        bool readsInParallel,
        int maxParallelReads,
        bool ordersSources);

    /// <summary>
    /// Logs the rows a union data set stacked from its sources, in the data set's field order (FDW-6946).
    /// </summary>
    [MessageLogging(
        EventId = 11047,
        Level = LogLevel.Debug,
        Message = "Data set '{dataSetName}' stacked {rowCount} rows from its {sourceCount} sources as a union")]
    public static partial IGenericMessage UnionRowsStacked(
        ILogger<T> logger,
        string dataSetName,
        int sourceCount,
        int rowCount);

    /// <summary>
    /// Logs when no DataStoreType is found for a given store type name.
    /// </summary>
    [MessageLogging(
        EventId = 31009,
        Level = LogLevel.Warning,
        Message = "No DataStoreType found for '{storeTypeName}'. Container cannot be built.")]
    public static partial IGenericMessage NoDataStoreTypeFound(
        ILogger<T> logger,
        string storeTypeName);

    /// <summary>
    /// Logs when a DataStore configuration is missing Implementation.
    /// </summary>
    [MessageLogging(
        EventId = 61008,
        Level = LogLevel.Error,
        Message = "DataStore '{dataStoreName}' has no Implementation configured. Cannot determine store type for container building.")]
    public static partial IGenericMessage DataStoreMissingImplementation(
        ILogger<T> logger,
        string dataStoreName);

    /// <summary>
    /// Logs when a DataStore is not found for a source during container building.
    /// </summary>
    [MessageLogging(
        EventId = 31008,
        Level = LogLevel.Error,
        Message = "DataStore '{dataStoreName}' not found in configuration. Cannot build container from source.")]
    public static partial IGenericMessage DataStoreNotFoundForSource(
        ILogger<T> logger,
        string dataStoreName);

    /// <summary>
    /// Logs when access is denied to a container that requires a specific permission.
    /// </summary>
    [MessageLogging(
        EventId = 101000,
        Level = LogLevel.Warning,
        Message = "Access denied to container '{containerName}' — requires permission '{requiredPermission}'",
        ClientMessage = "You may not read some of the data this asks for. Ask an administrator for access.")]
    public static partial IGenericMessage ContainerAccessDenied(
        ILogger<T> logger,
        string containerName,
        string requiredPermission);

    /// <summary>
    /// Logs when the DataStore was resolved but has no ConnectionId (empty Guid).
    /// </summary>
    [MessageLogging(
        EventId = 61022,
        Level = LogLevel.Error,
        Message = "DataStore '{dataStoreName}' has no ConnectionId. Cannot route container command.")]
    public static partial IGenericMessage DataStoreHasNoConnectionId(
        ILogger<T> logger,
        string dataStoreName);

    /// <summary>
    /// Logs when the connection referenced by DataStore.ConnectionId cannot be resolved from the provider.
    /// </summary>
    [MessageLogging(
        EventId = 31010,
        Level = LogLevel.Error,
        Message = "Connection for DataStore '{dataStoreName}' (ConnectionId={connectionId}) could not be resolved: {reason}")]
    public static partial IGenericMessage DataStoreConnectionNotResolved(
        ILogger<T> logger,
        string dataStoreName,
        string connectionId,
        string reason);

    /// <summary>
    /// Logs the start of opening a streaming record-source cursor over a container.
    /// </summary>
    [MessageLogging(
        EventId = 11037,
        Level = LogLevel.Debug,
        Message = "Opening record-source cursor on container '{container}' in DataStore '{dataStore}'")]
    public static partial IGenericMessage OpeningRecordSource(
        ILogger<T> logger,
        string dataStore,
        string container);

    /// <summary>
    /// Logs when the resolved connection cannot stream a record-source cursor.
    /// </summary>
    [MessageLogging(
        EventId = 61009,
        Level = LogLevel.Error,
        Message = "Connection for DataStore '{dataStoreName}' does not support streaming record sources (IRecordSourceConnection).")]
    public static partial IGenericMessage RecordSourceNotSupported(
        ILogger<T> logger,
        string dataStoreName);

    /// <summary>
    /// Logs when a streaming record-source cursor was opened successfully.
    /// </summary>
    [MessageLogging(
        EventId = 11038,
        Level = LogLevel.Debug,
        Message = "Record-source cursor opened on container '{container}' in DataStore '{dataStore}'")]
    public static partial IGenericMessage RecordSourceOpened(
        ILogger<T> logger,
        string dataStore,
        string container);

    // Federated dataset execution logging (5200-5279)

    /// <summary>
    /// Logs the start of federated dataset execution.
    /// </summary>
    [MessageLogging(
        EventId = 11039,
        Level = LogLevel.Trace,
        Message = "Executing distributed dataset '{dataSetName}' across {sourceCount} sources")]
    public static partial IGenericMessage ExecutingDistributedDataSetInternal(
        ILogger<T> logger,
        string dataSetName,
        int sourceCount);

    /// <summary>
    /// Logs the count of decomposed filters.
    /// </summary>
    [MessageLogging(
        EventId = 11040,
        Level = LogLevel.Debug,
        Message = "Filter decomposed into {filterCount} source-specific filters")]
    public static partial IGenericMessage FilterDecomposed(
        ILogger<T> logger,
        int filterCount);

    /// <summary>
    /// Logs the query built for a source.
    /// </summary>
    [MessageLogging(
        EventId = 11041,
        Level = LogLevel.Debug,
        Message = "Built query for source '{sourceName}': Container='{containerName}', Connection='{connectionName}', HasFilter={hasFilter}")]
    public static partial IGenericMessage BuiltSourceQuery(
        ILogger<T> logger,
        string sourceName,
        string containerName,
        string connectionName,
        bool hasFilter);

    /// <summary>
    /// Logs when a source query is being executed.
    /// </summary>
    [MessageLogging(
        EventId = 11042,
        Level = LogLevel.Debug,
        Message = "Executing source query: Source='{sourceName}', Container='{containerName}'")]
    public static partial IGenericMessage ExecutingSourceQuery(
        ILogger<T> logger,
        string sourceName,
        string containerName);

    /// <summary>
    /// Logs when all source queries complete.
    /// </summary>
    [MessageLogging(
        EventId = 11043,
        Level = LogLevel.Information,
        Message = "All source queries completed in {totalMs}ms (parallel execution)")]
    public static partial IGenericMessage SourceQueriesCompleted(
        ILogger<T> logger,
        double totalMs);

    /// <summary>
    /// Logs join operation details.
    /// </summary>
    [MessageLogging(
        EventId = 11044,
        Level = LogLevel.Debug,
        Message = "Joined '{leftSource}' with '{rightSource}' on {columnPairs} column pair(s) using {joinType} join - Result count: {count}")]
    public static partial IGenericMessage JoinCompleted(
        ILogger<T> logger,
        string leftSource,
        string rightSource,
        int columnPairs,
        string joinType,
        int count);

    // Trace/Debug logging for execution flow (5206-5215)

    /// <summary>
    /// Logs entry into container execution with resolution strategy.
    /// </summary>
    [MessageLogging(
        EventId = 11337,
        Level = LogLevel.Trace,
        Message = "ExecuteContainer entering: DataStore='{dataStoreName}', Path='{pathName}', Container='{containerName}'")]
    public static partial IGenericMessage ExecuteContainerEntering(
        ILogger<T> logger,
        string dataStoreName,
        string? pathName,
        string containerName);

    /// <summary>
    /// Logs entry into source query execution.
    /// </summary>
    [MessageLogging(
        EventId = 11338,
        Level = LogLevel.Trace,
        Message = "ExecuteSourceQuery entering: Source='{sourceName}', Connection='{connectionName}'")]
    public static partial IGenericMessage ExecuteSourceQueryEntering(
        ILogger<T> logger,
        string sourceName,
        string connectionName);

    /// <summary>
    /// Logs the resolved DataStore type during container building.
    /// </summary>
    [MessageLogging(
        EventId = 11339,
        Level = LogLevel.Debug,
        Message = "Resolved DataStoreType '{storeTypeName}' for DataStore '{dataStoreName}'")]
    public static partial IGenericMessage DataStoreTypeResolved(
        ILogger<T> logger,
        string storeTypeName,
        string dataStoreName);

    /// <summary>
    /// Logs when field mappings are resolved for a dataset source.
    /// </summary>
    [MessageLogging(
        EventId = 11340,
        Level = LogLevel.Trace,
        Message = "Resolved {mappingCount} field mappings for source '{sourceName}'")]
    public static partial IGenericMessage FieldMappingsResolved(
        ILogger<T> logger,
        int mappingCount,
        string sourceName);

    /// <summary>
    /// Logs source query result with row count.
    /// </summary>
    [MessageLogging(
        EventId = 11341,
        Level = LogLevel.Debug,
        Message = "Source query for '{sourceName}' returned in {elapsedMs}ms")]
    public static partial IGenericMessage SourceQueryCompleted(
        ILogger<T> logger,
        string sourceName,
        double elapsedMs);

    // ═══════════════════════════════════════════════════════════════════════════
    // Transaction Events
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>
    /// Logs when a connection does not support transactions.
    /// </summary>
    [MessageLogging(
        EventId = 61010,
        Level = LogLevel.Error,
        Message = "Connection '{connectionName}' does not support transactions")]
    public static partial IGenericMessage TransactionNotSupported(ILogger<T> logger, string connectionName);

    // Why Error: the caller sent a vectorized command to a store that cannot hold vectors; it fails, and the caller is told.
    /// <summary>
    /// Logs a vectorized command refused because the store's connection is not vectorized (FDW-1354).
    /// </summary>
    [MessageLogging(
        EventId = 21013,
        Level = LogLevel.Warning,
        Message = "Data store '{dataStore}' does not hold vectors: its connection is not vectorized, so the {commandType} command is refused")]
    public static partial IGenericMessage VectorizedNotSupported(ILogger<T> logger, string dataStore, string commandType);


    /// <summary>
    /// Logs when beginning a transaction fails.
    /// </summary>
    [MessageLogging(
        EventId = 71009,
        Level = LogLevel.Error,
        Message = "Failed to begin transaction on connection '{connectionName}': {reason}")]
    public static partial IGenericMessage BeginTransactionFailed(ILogger<T> logger, string connectionName, string reason);

    /// <summary>
    /// Logs a command sent to a transaction scope that had already ended (FDW-10131).
    /// </summary>
    [MessageLogging(
        EventId = 41764,
        Level = LogLevel.Error,
        Message = "A '{commandType}' command was sent to the transaction on connection '{connectionName}' after it had ended")]
    public static partial IGenericMessage TransactionEnded(ILogger<T> logger, string connectionName, string commandType);

    /// <summary>
    /// Logs a command of a transaction whose container is not declared (FDW-10131).
    /// </summary>
    [MessageLogging(
        EventId = 61964,
        Level = LogLevel.Error,
        Message = "Container '{container}', which a command of the transaction on connection '{connectionName}' uses, is not declared")]
    public static partial IGenericMessage TransactionContainerNotDeclared(ILogger<T> logger, string connectionName, string container);

    /// <summary>Traces that one of the host's own services reaches a store the host declares as a caller that is not the system context (FDW-10431).</summary>
    [MessageLogging(EventId = 11050, Level = LogLevel.Trace,
        Message = "A host service reaches the declared data store '{dataStore}' (container '{container}') as its caller")]
    public static partial IGenericMessage HostServiceReachesDeclaredStore(ILogger<T> logger, string dataStore, string container);

    /// <summary>
    /// Traces when a transaction scope is opened via the DataGateway.
    /// </summary>
    [MessageLogging(
        EventId = 11342,
        Level = LogLevel.Trace,
        Message = "Transaction scope opened on connection '{connectionName}'")]
    public static partial IGenericMessage TransactionScopeOpened(ILogger<T> logger, string connectionName);

    /// <summary>
    /// Logs when a command is executed with a mismatched connection in a transaction scope.
    /// </summary>
    [MessageLogging(
        EventId = 41004,
        Level = LogLevel.Error,
        Message = "Transaction was opened on connection '{transactionConnectionName}' but command targets '{commandConnectionName}'")]
    public static partial IGenericMessage TransactionConnectionMismatch(
        ILogger<T> logger,
        string transactionConnectionName,
        string commandConnectionName);

    /// <summary>
    /// Logs when field-name renaming (physical→logical) is applied to source rows.
    /// </summary>
    [MessageLogging(
        EventId = 11045,
        Level = LogLevel.Debug,
        Message = "Applying {mappingCount} physical→logical field renames on rows from source '{sourceName}'")]
    public static partial IGenericMessage ApplyingFieldRename(
        ILogger<T> logger,
        int mappingCount,
        string sourceName);

    /// <summary>
    /// Logs when a non-query (write) command targets a DataSet that does not resolve to exactly
    /// one source — a write has no unambiguous target across multiple sources, so it fails loud.
    /// </summary>
    [MessageLogging(
        EventId = 41005,
        Level = LogLevel.Error,
        Message = "Write command '{commandType}' targets DataSet '{dataSetName}' which has {sourceCount} sources; a write requires exactly one source")]
    public static partial IGenericMessage DataSetWriteRequiresSingleSource(
        ILogger<T> logger,
        string commandType,
        string dataSetName,
        int sourceCount);

    /// <summary>
    /// Logs when a dataset strategy receives an execution context of an unexpected concrete type
    /// (it cannot read the providers it needs). Fail loud — no fallback.
    /// </summary>
    [MessageLogging(
        EventId = 11046,
        Level = LogLevel.Error,
        Message = "DataSet '{dataSetName}' strategy received an unsupported execution context type '{contextType}'")]
    public static partial IGenericMessage DataSetContextInvalid(
        ILogger<T> logger,
        string dataSetName,
        string contextType);

    /// <summary>
    /// Logs when a Compound dataset's sources span more than one data store (Compound pushes the join
    /// down to a single store, so cross-store sources are invalid — fail loud).
    /// </summary>
    [MessageLogging(
        EventId = 21007,
        Level = LogLevel.Error,
        Message = "Compound DataSet '{dataSetName}' has sources spanning {storeCount} data stores; a compound (pushed-down) join requires a single store",
        ClientMessage = "Compound DataSet '{dataSetName}' has sources spanning {storeCount} data stores; a compound (pushed-down) join requires a single store")]
    public static partial IGenericMessage CompoundSourcesSpanStores(
        ILogger<T> logger,
        string dataSetName,
        int storeCount);

    /// <summary>
    /// Logs when a Compound dataset cannot push its join down to the resolved store (the connection
    /// does not advertise the compound-query capability). Fail loud — never degrade to in-memory.
    /// </summary>
    [MessageLogging(
        EventId = 11048,
        Level = LogLevel.Error,
        Message = "Compound DataSet '{dataSetName}' cannot push its join down to store '{dataStore}': {reason}")]
    public static partial IGenericMessage CompoundPushdownUnavailable(
        ILogger<T> logger,
        string dataSetName,
        string dataStore,
        string reason);

    /// <summary>
    /// Logs when a Federated dataset has no resolvable federation strategy (the configured strategy
    /// name is missing or not a registered FederationStrategies member). Fail loud — no default.
    /// </summary>
    [MessageLogging(
        EventId = 61014,
        Level = LogLevel.Error,
        Message = "Federated DataSet '{dataSetName}' has no resolvable federation strategy: {reason}",
        ClientMessage = "Federated DataSet '{dataSetName}' has no resolvable federation strategy",
        TypeCode = new[] { 'D', 'A', 'T', 'A', 'G', 'A', 'T', 'E', 'W', 'A', 'Y' })]
    public static partial IGenericMessage FederationStrategyMissing(
        ILogger<T> logger,
        string dataSetName,
        string reason);

    /// <summary>
    /// Logs when a Federated source's connection does not advertise the record-source capability
    /// (<c>IRecordSourceConnection</c>), so the cross-store in-memory join cannot pull it as
    /// <c>DataRecord</c>. Fail loud — no fallback to a materializing path (NO FALLBACKS).
    /// </summary>
    [MessageLogging(
        EventId = 61015,
        Level = LogLevel.Error,
        Message = "Federated DataSet '{dataSetName}' source '{sourceName}' connection '{connectionName}' does not support record-source streaming (IRecordSourceConnection); a federated in-memory join requires record-source-capable connections",
        ClientMessage = "Federated DataSet '{dataSetName}' source '{sourceName}' connection '{connectionName}' does not support record-source streaming (IRecordSourceConnection); a federated in-memory join requires record-source-capable connections")]
    public static partial IGenericMessage FederatedSourceNotRecordCapable(
        ILogger<T> logger,
        string dataSetName,
        string sourceName,
        string connectionName);

    /// <summary>
    /// Logs when reading a record from a Federated source's record-source cursor failed (a per-record
    /// parse/convert error surfaced as a failed result). Fail loud — do not silently drop the record.
    /// </summary>
    [MessageLogging(
        EventId = 91008,
        Level = LogLevel.Error,
        Message = "Federated DataSet '{dataSetName}' source '{sourceName}' failed to read a record: {reason}",
        ClientMessage = "Federated DataSet '{dataSetName}' source '{sourceName}' failed to read a record")]
    public static partial IGenericMessage FederatedRecordReadFailed(
        ILogger<T> logger,
        string dataSetName,
        string sourceName,
        string reason);

    /// <summary>Logs a Federated join refused because the read was built without the policy that says how a join in memory matches text.</summary>
    [MessageLogging(EventId = 91990, Level = LogLevel.Error,
        Message = "DataSet '{dataSetName}' was not joined: the read was built without the policy that says whether a join in memory ignores case (IInMemoryJoinPolicy)")]
    public static partial IGenericMessage JoinPolicyMissing(ILogger<T> logger, string dataSetName);

    /// <summary>Logs that the host registered the data gateway domain but nothing registered the policy a gateway is built with, which says whether a join in memory ignores case.</summary>
    [MessageLogging(EventId = 91991, Level = LogLevel.Critical,
        Message = "The data gateway domain is registered but nothing registered IInMemoryJoinPolicy, which says whether a join run in memory ignores case; register the Settings service type (Fdw.Services.Settings, SettingsServiceTypes), which registers it; the host does not start",
        ClientMessage = "The data gateway domain needs the Settings service type to be registered, and it is not")]
    public static partial IGenericMessage JoinPolicyNotRegistered(ILogger<T> logger);

    /// <summary>Logs that the host registered the data gateway domain but nothing registered the federation settings a gateway is built with.</summary>
    [MessageLogging(EventId = 91992, Level = LogLevel.Critical,
        Message = "The data gateway domain is registered but nothing registered FederationSettings, the strategy a Federated data set that states none reads under; register the data store domain (Fdw.Services.Data, DataStoreServiceTypes), which registers them; the host does not start",
        ClientMessage = "The data gateway domain needs the data store domain to be registered, and it is not")]
    public static partial IGenericMessage FederationSettingsNotRegistered(ILogger<T> logger);
}
