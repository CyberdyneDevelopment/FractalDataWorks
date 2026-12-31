using System;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Logging;

/// <summary>MessageLogging for the read of every row of a data set, streamed from one query or read in pages.</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATASETSTREAM")]
public static partial class DataSetRowStreamLog<T>
{
    /// <summary>A data set's rows are read from one open query.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="dataSet">The data set.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 11001, Level = LogLevel.Debug, Message = "Data set '{dataSet}': every row is read from one open query")]
    public static partial IGenericMessage Streaming(ILogger<T> logger, string dataSet);

    /// <summary>A data set's kind or its source's connection does not stream, so it is read in pages.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="dataSet">The data set.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 11002, Level = LogLevel.Debug, Message = "Data set '{dataSet}' does not stream, so every row is read in pages")]
    public static partial IGenericMessage NotStreamed(ILogger<T> logger, string dataSet);

    /// <summary>An open query was closed because it had been open long enough; the rows go on from a new one.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="dataSet">The data set.</param>
    /// <param name="rows">How many rows were passed.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 11003, Level = LogLevel.Debug, Message = "Data set '{dataSet}': the open query was closed after row {rows}, and the read goes on from there with a new one")]
    public static partial IGenericMessage ClosedForNow(ILogger<T> logger, string dataSet, int rows);

    /// <summary>Closing an open query between two batches threw.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">What was thrown.</param>
    /// <param name="dataSet">The data set.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 71003, Level = LogLevel.Warning, Message = "Data set '{dataSet}': its open query could not be closed cleanly between two batches")]
    public static partial IGenericMessage CloseThrew(ILogger<T> logger, Exception exception, string dataSet);

    /// <summary>A stream that failed before its first row is given up for pages, whose own answer the caller gets.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="dataSet">The data set.</param>
    /// <param name="reason">Why the stream did not start.</param>
    /// <returns>The message.</returns>
    // Why Warning: the caller still gets the rows, but every page costs the store the rows before it, so a large data set is read far more slowly.
    [MessageLogging(EventId = 71001, Level = LogLevel.Warning, Message = "Data set '{dataSet}' could not be streamed and is read in pages instead: {reason}")]
    public static partial IGenericMessage StreamNotStarted(ILogger<T> logger, string dataSet, string reason);

    /// <summary>A data set changed while its rows were read, so that it streams no longer.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="dataSet">The data set.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 71004, Level = LogLevel.Warning, Message = "Data set '{dataSet}' was changed while its rows were read, so the read could not go on")]
    public static partial IGenericMessage NoLongerStreams(ILogger<T> logger, string dataSet);

    /// <summary>The source of an open query handed over no batch where it had one to hand over.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="dataSet">The data set.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 71005, Level = LogLevel.Error,
        Message = "Data set '{dataSet}': its source answered a batch of rows with nothing, so the read could not go on",
        ClientMessage = "The source of data set '{dataSet}' answered with no rows where there were some")]
    public static partial IGenericMessage BatchMissing(ILogger<T> logger, string dataSet);

    /// <summary>The store threw while a data set's rows were streamed.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="exception">What was thrown.</param>
    /// <param name="dataSet">The data set.</param>
    /// <returns>The message.</returns>
    [MessageLogging(EventId = 71002, Level = LogLevel.Error,
        Message = "Data set '{dataSet}': its source stopped answering while its rows were read",
        ClientMessage = "The source of data set '{dataSet}' stopped answering while its rows were read")]
    public static partial IGenericMessage StreamThrew(ILogger<T> logger, Exception exception, string dataSet);
}
