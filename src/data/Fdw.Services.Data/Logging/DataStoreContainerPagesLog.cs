using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Logging;

/// <summary>
/// MessageLogging for reading the containers of all data stores one page at a time (FDW-2311).
/// EventId ranges: 11099 (done), 11961 (a description match), 61961-61962 (a containers table or a key to it that is not declared), 91095 (a row without
/// a column the page reads, 500).
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATA")]
public static partial class DataStoreContainerPagesLog<T>
{
    /// <summary>Logs that a page of containers was read.</summary>
    [MessageLogging(EventId = 11099, Level = LogLevel.Debug, Message = "A page of {count} data store containers was read (skip {skip}, take {take})")]
    public static partial IGenericMessage Paged(ILogger<T> logger, int count, int skip, int take);

    /// <summary>Logs how many of the containers asked about are described by a searched text (FDW-8144).</summary>
    [MessageLogging(EventId = 11961, Level = LogLevel.Trace, Message = "{found} of {asked} data store containers are described by the searched text")]
    public static partial IGenericMessage Described(ILogger<T> logger, int found, int asked);

    /// <summary>Logs that the containers table a search of descriptions joins to is not declared in its data store (FDW-8144).</summary>
    [MessageLogging(EventId = 61961, Level = LogLevel.Error,
        Message = "The container '{container}' is not declared in data store '{dataStore}', so the descriptions of what a container holds cannot be searched")]
    public static partial IGenericMessage ContainersNotDeclared(ILogger<T> logger, string container, string dataStore);

    /// <summary>Logs a table of what a container holds that does not declare exactly one key to the containers table (FDW-8144).</summary>
    [MessageLogging(EventId = 61962, Level = LogLevel.Error,
        Message = "The container '{table}' declares {declared} single-field key(s) to '{container}' that can be joined, not one, so its descriptions cannot be searched")]
    public static partial IGenericMessage ContainerKeyNotDeclared(ILogger<T> logger, string table, string container, int declared);

    /// <summary>Logs a container row without a column the page reads.</summary>
    [MessageLogging(EventId = 91095, Level = LogLevel.Error, Message = "A data container row lacks the column '{column}' that a page of containers reads")]
    public static partial IGenericMessage ColumnMissing(ILogger<T> logger, string column);
}
