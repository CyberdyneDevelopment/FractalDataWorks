using Fdw.Messages;
using Fdw.MessageLogging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Logging;

/// <summary>MessageLogging for a refused datum type statement.</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATUMREAD")]
public static partial class DatumTypeStatementLog<T>
{
    /// <summary>DatumTypeStatementStatesBoth: the read states both lists.</summary>
    [MessageLogging(EventId = 20001, Level = LogLevel.Warning, Message = "A read states both datum types to return and datum types to leave out",
        ClientMessage = "State the datum types to return or the ones to leave out, not both.")]
    public static partial IGenericMessage DatumTypeStatementStatesBoth(ILogger<T> logger);

    /// <summary>DatumTypeStatementOnDataSet: a data set read states datum types.</summary>
    [MessageLogging(EventId = 20002, Level = LogLevel.Warning, Message = "A read of data set '{dataSet}' states datum types, which a data set read does not support yet",
        ClientMessage = "A data set read does not support returned or left-out datum types yet.")]
    public static partial IGenericMessage DatumTypeStatementOnDataSet(ILogger<T> logger, string dataSet);

    /// <summary>DatumTypeStatementUnknown: the read states a datum type that is not one.</summary>
    [MessageLogging(EventId = 21002, Level = LogLevel.Warning, Message = "A read states datum type '{datumType}', which is not one of the datum types",
        ClientMessage = "Datum type '{datumType}' is not one of the datum types.")]
    public static partial IGenericMessage DatumTypeStatementUnknown(ILogger<T> logger, string datumType);
}
