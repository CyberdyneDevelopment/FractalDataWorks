using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data;

/// <summary>
/// Source-generated logging methods for DataSetProvider.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATA")]
public static partial class DataSetProviderLog<T>
{
    /// <summary>Logs retrieval of a DataSet from registry.</summary>
    [MessageLogging(EventId = 11066, Level = LogLevel.Debug, Message = "Retrieved DataSet '{dataSetName}' from registry")]
    public static partial IGenericMessage DataSetRetrieved(ILogger<T> logger, string dataSetName);

    /// <summary>Logs when a DataSet is not found in registry.</summary>
    [MessageLogging(EventId = 31011, Level = LogLevel.Warning, Message = "DataSet '{dataSetName}' not found in registry")]
    public static partial IGenericMessage DataSetNotFound(ILogger<T> logger, string dataSetName);

    /// <summary>Logs retrieval of all DataSets from registry.</summary>
    [MessageLogging(EventId = 11067, Level = LogLevel.Information, Message = "Retrieved {count} DataSets from registry")]
    public static partial IGenericMessage AllDataSetsRetrieved(ILogger<T> logger, int count);

    /// <summary>Logs registration of a DataSet.</summary>
    [MessageLogging(EventId = 11068, Level = LogLevel.Information, Message = "Registered DataSet '{dataSetName}' with {sourceCount} sources")]
    public static partial IGenericMessage DataSetRegistered(ILogger<T> logger, string dataSetName, int sourceCount);

    /// <summary>Logs unregistration of a DataSet.</summary>
    [MessageLogging(EventId = 11069, Level = LogLevel.Information, Message = "Unregistered DataSet '{dataSetName}'")]
    public static partial IGenericMessage DataSetUnregistered(ILogger<T> logger, string dataSetName);

    /// <summary>Logs selection of default source for a DataSet.</summary>
    [MessageLogging(EventId = 11070, Level = LogLevel.Information, Message = "Selected default source '{sourceName}' for DataSet '{dataSetName}' (Priority: {priority})")]
    public static partial IGenericMessage DefaultSourceSelected(
        ILogger<T> logger,
        string dataSetName,
        string sourceName,
        int priority);

    /// <summary>Logs retrieval of a source from a DataSet.</summary>
    [MessageLogging(EventId = 11071, Level = LogLevel.Debug, Message = "Retrieved source '{sourceName}' from DataSet '{dataSetName}'")]
    public static partial IGenericMessage SourceRetrieved(ILogger<T> logger, string dataSetName, string sourceName);

    /// <summary>Logs when a source is not found in a DataSet.</summary>
    [MessageLogging(EventId = 31012, Level = LogLevel.Warning, Message = "Source '{sourceName}' not found in DataSet '{dataSetName}'")]
    public static partial IGenericMessage SourceNotFound(ILogger<T> logger, string dataSetName, string sourceName);

    /// <summary>Logs retrieval of field mappings for a source.</summary>
    [MessageLogging(EventId = 11072, Level = LogLevel.Debug, Message = "Retrieved {count} field mappings for source '{sourceName}' in DataSet '{dataSetName}'")]
    public static partial IGenericMessage FieldMappingsRetrieved(
        ILogger<T> logger,
        string dataSetName,
        string sourceName,
        int count);

    /// <summary>Logs successful resolution of a record type.</summary>
    [MessageLogging(EventId = 11073, Level = LogLevel.Debug, Message = "Resolved record type '{typeName}' for DataSet '{dataSetName}'")]
    public static partial IGenericMessage RecordTypeResolved(ILogger<T> logger, string dataSetName, string typeName);

    /// <summary>Logs failure to resolve a record type.</summary>
    [MessageLogging(EventId = 91010, Level = LogLevel.Error, Message = "Failed to resolve record type '{recordTypeName}' for DataSet '{dataSetName}': {error}")]
    public static partial IGenericMessage RecordTypeResolutionFailed(
        ILogger<T> logger,
        string dataSetName,
        string recordTypeName,
        string error);

    // ============================================================
    // Dual-Source Provider Logging (EventId 5120-5129)
    // ============================================================

    /// <summary>Logs when the configured index is rebuilt.</summary>
    [MessageLogging(EventId = 11074, Level = LogLevel.Information, Message = "DataSet index rebuilt: {dataSetCount} datasets, {sourceCount} sources")]
    public static partial IGenericMessage DataSetIndexRebuilt(ILogger<T> logger, int dataSetCount, int sourceCount);

    /// <summary>Logs when a DataSet is retrieved by ID.</summary>
    [MessageLogging(EventId = 11075, Level = LogLevel.Debug, Message = "DataSet retrieved by ID '{id}' from {source}")]
    public static partial IGenericMessage DataSetRetrievedById(ILogger<T> logger, Guid id, string source);

    /// <summary>Logs when a Source is retrieved by ID.</summary>
    [MessageLogging(EventId = 11076, Level = LogLevel.Debug, Message = "Source retrieved by ID '{sourceId}'")]
    public static partial IGenericMessage SourceRetrievedById(ILogger<T> logger, Guid sourceId);

    /// <summary>Logs when a DataSet with the specified ID is not found.</summary>
    [MessageLogging(EventId = 31013, Level = LogLevel.Warning, Message = "DataSet with ID '{id}' not found")]
    public static partial IGenericMessage DataSetByIdNotFound(ILogger<T> logger, Guid id);

    /// <summary>Logs when a Source with the specified ID is not found.</summary>
    [MessageLogging(EventId = 31014, Level = LogLevel.Warning, Message = "Source with ID '{sourceId}' not found")]
    public static partial IGenericMessage SourceByIdNotFound(ILogger<T> logger, Guid sourceId);

    /// <summary>Logs when a container is resolved for a source.</summary>
    [MessageLogging(EventId = 11077, Level = LogLevel.Debug, Message = "Resolved container for source '{sourceId}' using ContainerId '{containerId}'")]
    public static partial IGenericMessage ContainerResolvedForSource(ILogger<T> logger, Guid sourceId, Guid containerId);

    /// <summary>Logs when a source has no ContainerId set.</summary>
    [MessageLogging(EventId = 41006, Level = LogLevel.Warning, Message = "Source '{sourceId}' has no ContainerId set")]
    public static partial IGenericMessage SourceHasNoContainerId(ILogger<T> logger, Guid sourceId);

    /// <summary>Logs when a configuration change is detected.</summary>
    [MessageLogging(EventId = 11078, Level = LogLevel.Debug, Message = "Configuration change detected, rebuilding DataSet indexes")]
    public static partial IGenericMessage ConfigurationChangeDetected(ILogger<T> logger);

    // ============================================================
    // Trace Methods (5170-5179)
    // ============================================================

    /// <summary>Traces entry into DataSetProvider.GetDataSet.</summary>
    [MessageLogging(EventId = 11079, Level = LogLevel.Trace, Message = "Entering DataSetProvider.GetDataSet for '{dataSetName}'")]
    public static partial IGenericMessage TraceGetDataSetEntry(ILogger<T> logger, string dataSetName);

    /// <summary>Traces entry into DataSetProvider.GetAllDataSets.</summary>
    [MessageLogging(EventId = 11080, Level = LogLevel.Trace, Message = "Entering DataSetProvider.GetAllDataSets")]
    public static partial IGenericMessage TraceGetAllDataSetsEntry(ILogger<T> logger);

    /// <summary>Traces entry into DataSetProvider.RegisterDataSet.</summary>
    [MessageLogging(EventId = 11081, Level = LogLevel.Trace, Message = "Entering DataSetProvider.RegisterDataSet for '{dataSetName}'")]
    public static partial IGenericMessage TraceRegisterDataSetEntry(ILogger<T> logger, string dataSetName);

    /// <summary>Traces entry into DataSetProvider.GetDefaultSource.</summary>
    [MessageLogging(EventId = 11082, Level = LogLevel.Trace, Message = "Entering DataSetProvider.GetDefaultSource for DataSet '{dataSetName}'")]
    public static partial IGenericMessage TraceGetDefaultSourceEntry(ILogger<T> logger, string dataSetName);

    /// <summary>Traces entry into DataSetProvider.GetSource.</summary>
    [MessageLogging(EventId = 11083, Level = LogLevel.Trace, Message = "Entering DataSetProvider.GetSource for DataSet '{dataSetName}', Source '{sourceName}'")]
    public static partial IGenericMessage TraceGetSourceEntry(ILogger<T> logger, string dataSetName, string sourceName);

    /// <summary>Traces entry into DataSetProvider.GetFieldMappings.</summary>
    [MessageLogging(EventId = 11084, Level = LogLevel.Trace, Message = "Entering DataSetProvider.GetFieldMappings for DataSet '{dataSetName}', Source '{sourceName}'")]
    public static partial IGenericMessage TraceGetFieldMappingsEntry(ILogger<T> logger, string dataSetName, string sourceName);

    /// <summary>Traces entry into DataSetProvider.GetRecordType.</summary>
    [MessageLogging(EventId = 11085, Level = LogLevel.Trace, Message = "Entering DataSetProvider.GetRecordType for DataSet '{dataSetName}'")]
    public static partial IGenericMessage TraceGetRecordTypeEntry(ILogger<T> logger, string dataSetName);

    /// <summary>Traces entry into DataSetProvider.GetDataSetById.</summary>
    [MessageLogging(EventId = 11086, Level = LogLevel.Trace, Message = "Entering DataSetProvider.GetDataSetById for Id '{id}'")]
    public static partial IGenericMessage TraceGetDataSetByIdEntry(ILogger<T> logger, Guid id);

    /// <summary>Traces entry into DataSetProvider.GetSourceById.</summary>
    [MessageLogging(EventId = 11087, Level = LogLevel.Trace, Message = "Entering DataSetProvider.GetSourceById for SourceId '{sourceId}'")]
    public static partial IGenericMessage TraceGetSourceByIdEntry(ILogger<T> logger, Guid sourceId);

    /// <summary>Traces entry into DataSetProvider.ResolveContainerForSource.</summary>
    [MessageLogging(EventId = 11088, Level = LogLevel.Trace, Message = "Entering DataSetProvider.ResolveContainerForSource for SourceId '{sourceId}'")]
    public static partial IGenericMessage TraceResolveContainerForSourceEntry(ILogger<T> logger, Guid sourceId);

    /// <summary>Logs when cfg DataSet loading fails. The read is returned as a failure, not as an empty list (FDW-3630).</summary>
    [MessageLogging(EventId = 71019, Level = LogLevel.Error, Message = "Failed to load cfg DataSets from database: {reason}",
        ClientMessage = "The data sets could not be read from the configuration store",
        TypeCode = new[] { 'D', 'A', 'T', 'A', 'S', 'E', 'T', 'P', 'R', 'O', 'V', 'I', 'D', 'E', 'R' })]
    public static partial IGenericMessage CfgDataSetLoadFailed(ILogger<T> logger, string reason);

    /// <summary>Logs when a field lookup by name fails on a built dataset.</summary>
    [MessageLogging(EventId = 31015, Level = LogLevel.Warning, Message = "[DataSet] Field '{fieldName}' not found in dataset '{datasetName}'", ClientMessage = "Field '{fieldName}' was not found in data set '{datasetName}'.")]
    public static partial IGenericMessage FieldNotFoundInDataSet(ILogger<T> logger, string fieldName, string datasetName);

    /// <summary>Logs a data set provider that was built with no configuration source, so it cannot list the data sets (FDW-3630). The number is in the Configuration category (6).</summary>
    [MessageLogging(EventId = 60360, Level = LogLevel.Error, Message = "The data set provider has no configuration provider, so it cannot list the data sets",
        ClientMessage = "The data set provider has no configuration source, so it cannot list the data sets")]
    public static partial IGenericMessage ConfigurationProviderMissing(ILogger<T> logger);

    /// <summary>Logs a read of one data set by name that failed. The failure is returned with this message; DataSetNotFound is only for a read that succeeded and found nothing (FDW-3630).</summary>
    [MessageLogging(EventId = 71134, Level = LogLevel.Error, Message = "The data set '{dataSetName}' could not be read from the configuration store: {reason}",
        ClientMessage = "The data set '{dataSetName}' could not be read from the configuration store")]
    public static partial IGenericMessage DataSetReadFailed(ILogger<T> logger, string dataSetName, string reason);

    /// <summary>Logs a read of one data set by id that failed. The failure is returned with this message; DataSetNotFound is only for a read that succeeded and found nothing (FDW-3630).</summary>
    [MessageLogging(EventId = 71135, Level = LogLevel.Error, Message = "The data set {dataSetId} could not be read from the configuration store: {reason}",
        ClientMessage = "The data set {dataSetId} could not be read from the configuration store")]
    public static partial IGenericMessage DataSetReadByIdFailed(ILogger<T> logger, Guid dataSetId, string reason);
}
