using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Logging;

/// <summary>MessageLogging definitions for <see cref="DataSetRowReader"/>.</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATA")]
public static partial class DataSetRowReaderLog<T>
{
    /// <summary>A data set holds more rows than the cap.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="name">The data set's name.</param>
    /// <param name="rowCap">The cap.</param>
    [MessageLogging(EventId = 131000, Level = LogLevel.Warning,
        Message = "Data set '{name}' holds more than {rowCap} rows, which is more than a calculation may read",
        ClientMessage = "Data set '{name}' holds more than {rowCap} rows, which is more than a calculation may read")]
    public static partial IGenericMessage OverRowCap(ILogger<T> logger, string name, int rowCap);

    /// <summary>The rows of a data set were read.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="name">The data set's name.</param>
    /// <param name="rowCount">How many rows were read.</param>
    [MessageLogging(EventId = 11100, Level = LogLevel.Debug,
        Message = "Read {rowCount} rows of data set '{name}'")]
    public static partial IGenericMessage Read(ILogger<T> logger, string name, int rowCount);

    /// <summary>Error: reading a data set's rows needs its name; an empty name is refused.</summary>
    [MessageLogging(EventId = 21801, Level = LogLevel.Error,
        Message = "Reading the rows of a data set needs its name, and the name given is empty")]
    public static partial IGenericMessage DataSetNameRequired(ILogger<T> logger);
}
