using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Roslyn.Commands.Logging;

/// <summary>
/// MessageLogging for <see cref="Conventions.Translators.FindMessageLoggingTranslator"/>.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("RCMD")]
public static partial class FindMessageLoggingTranslatorLog<T>
{
    /// <summary>Trace: MessageLogging attribute scan starting.</summary>
    [MessageLogging(EventId = 11041, Level = LogLevel.Trace,
        Message = "FindMessageLoggingTranslator scanning (projectFilter='{projectFilter}')")]
    public static partial IGenericMessage Scanning(ILogger<T> logger, string projectFilter);

    /// <summary>Information: the scan completed.</summary>
    [MessageLogging(EventId = 11042, Level = LogLevel.Information,
        Message = "FindMessageLoggingTranslator found {count} MessageLogging method(s)")]
    public static partial IGenericMessage Found(ILogger<T> logger, int count);
}
