using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Execution;

/// <summary>
/// MessageLogging methods for PredicatePushdownAnalyzer.
/// EventId range: 5201-5210
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATA")]
public static partial class PredicatePushdownLog<T>
{
    /// <summary>Logs that no filter was provided for predicate pushdown analysis.</summary>
    [MessageLogging(EventId = 11000, Level = LogLevel.Debug,
        Message = "No filter provided for predicate pushdown analysis")]
    public static partial IGenericMessage NoFilterProvided(ILogger<T> logger);

    /// <summary>Logs the start of filter decomposition across sources.</summary>
    [MessageLogging(EventId = 11001, Level = LogLevel.Trace,
        Message = "Decomposing filter for DataSet '{dataSetName}' across {sourceCount} sources")]
    public static partial IGenericMessage DecomposingFilter(ILogger<T> logger, string dataSetName, int sourceCount);

    /// <summary>Logs that a condition was routed to a specific source.</summary>
    [MessageLogging(EventId = 11002, Level = LogLevel.Debug,
        Message = "Routed condition on field '{fieldName}' to source '{sourceName}'")]
    public static partial IGenericMessage ConditionRouted(ILogger<T> logger, string fieldName, string sourceName);

    /// <summary>Logs that a part of a filter is applied to the rows a data set's sources join, not pushed to one source (FDW-5049).</summary>
    [MessageLogging(EventId = 11015, Level = LogLevel.Debug,
        Message = "A condition of data set '{dataSetName}' on {fields} is applied to the joined rows: no one source that applies filters holds every field it names outside an outer join's optional side")]
    public static partial IGenericMessage ConditionKeptForJoinedRows(ILogger<T> logger, string dataSetName, string fields);

    /// <summary>Logs that a field was not found in any source mappings.</summary>
    [MessageLogging(EventId = 31000, Level = LogLevel.Warning,
        Message = "Field '{fieldName}' not found in any source mappings for DataSet '{dataSetName}'")]
    public static partial IGenericMessage FieldNotMapped(ILogger<T> logger, string fieldName, string dataSetName);

    /// <summary>Logs that a source was not found in the DataSet.</summary>
    [MessageLogging(EventId = 31001, Level = LogLevel.Warning,
        Message = "Source '{sourceName}' not found in DataSet '{dataSetName}'")]
    public static partial IGenericMessage SourceNotFound(ILogger<T> logger, string sourceName, string dataSetName);

    /// <summary>Logs that a source does not support predicate pushdown.</summary>
    [MessageLogging(EventId = 11003, Level = LogLevel.Debug,
        Message = "Source '{sourceName}' does not support predicate pushdown - filter will be applied post-join")]
    public static partial IGenericMessage PushdownNotSupported(ILogger<T> logger, string sourceName);

    /// <summary>Logs that an optimized filter was generated for a source.</summary>
    [MessageLogging(EventId = 11004, Level = LogLevel.Information,
        Message = "Generated optimized filter for source '{sourceName}' with {conditionCount} conditions")]
    public static partial IGenericMessage FilterGenerated(ILogger<T> logger, string sourceName, int conditionCount);

    /// <summary>Logs the completion of filter decomposition.</summary>
    [MessageLogging(EventId = 11005, Level = LogLevel.Information,
        Message = "Filter decomposition complete - generated {filterCount} source-specific filters")]
    public static partial IGenericMessage DecompositionComplete(ILogger<T> logger, int filterCount);

    /// <summary>Logs that filter decomposition failed.</summary>
    [MessageLogging(EventId = 91000, Level = LogLevel.Error,
        Message = "Filter decomposition failed: {error}")]
    public static partial IGenericMessage DecompositionFailed(ILogger<T> logger, string error);

    /// <summary>Logs that filter translation failed.</summary>
    [MessageLogging(EventId = 91001, Level = LogLevel.Error,
        Message = "Filter translation failed: {error}")]
    public static partial IGenericMessage TranslationFailed(ILogger<T> logger, string error);
}
