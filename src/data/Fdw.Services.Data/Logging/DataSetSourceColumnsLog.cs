using Fdw.Messages;
using Fdw.MessageLogging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Logging;

/// <summary>Log messages of the check of the columns a data set's sources read against their containers (FDW-8596).</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATA")]
public static partial class DataSetSourceColumnsLog<T>
{
    /// <summary>Logs that a data set's save is about to check its sources' columns against their containers.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="dataSetName">The data set being saved.</param>
    /// <param name="storeCount">How many data stores its sources read.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11780, Level = LogLevel.Trace,
        Message = "Checking the columns of data set '{dataSetName}' against the containers of {storeCount} data store(s)")]
    public static partial IGenericMessage Checking(ILogger<T> logger, string dataSetName, int storeCount);

    /// <summary>Logs that a join pair was not judged, because one of its columns is not a column whose portable type is stated.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="dataSetName">The data set being saved.</param>
    /// <param name="joinOrdinal">The join the pair belongs to.</param>
    /// <param name="pairOrdinal">The pair within the join.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11781, Level = LogLevel.Trace,
        Message = "Data set '{dataSetName}' join {joinOrdinal} column pair {pairOrdinal} is not judged: a side is not a container column whose portable type is stated")]
    public static partial IGenericMessage PairNotJudged(ILogger<T> logger, string dataSetName, int joinOrdinal, int pairOrdinal);

    /// <summary>Logs that a data set's sources read only columns their containers have, and its join pairs are alike.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="dataSetName">The data set being saved.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 11782, Level = LogLevel.Trace,
        Message = "The columns of data set '{dataSetName}' are in their containers and its join pairs are alike")]
    public static partial IGenericMessage Checked(ILogger<T> logger, string dataSetName);

    /// <summary>Logs that a data set was written into a unit the caller opened, which no save prepared, so its columns were never checked.</summary>
    /// <param name="logger">The logger that records the event.</param>
    /// <param name="dataSetName">The data set that was written.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(EventId = 91780, Level = LogLevel.Error,
        Message = "Data set '{dataSetName}' was written into a unit the caller opened: its columns are checked against their containers before a unit opens, never inside it, because the containers are read on another connection; save the data set without a unit of your own",
        ClientMessage = "A data set can be saved only by a save that opens its own unit")]
    public static partial IGenericMessage NotChecked(ILogger<T> logger, string dataSetName);
}
