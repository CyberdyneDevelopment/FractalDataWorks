using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Commands.Data.Abstractions.Logging;

/// <summary>
/// MessageLogging methods for data command operations.
/// EventId range: 2001-2050.
/// </summary>
/// <remarks>
/// Note: EventId 2001 is reserved for MsSql Translator in MsSqlTranslatorLog.
/// </remarks>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATAABSTRACTIONS")]
public static partial class DataCommandLog<T>
{
    /// <summary>
    /// Logs that a data command translator was registered.
    /// </summary>
    [MessageLogging(EventId = 11000, Level = LogLevel.Information,
        Message = "Registered data command translator: {translatorName} ({translatorType})")]
    public static partial IGenericMessage TranslatorRegistered(ILogger<T> logger, string translatorName, string translatorType);
}
