using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Roslyn.Commands.Logging;

/// <summary>
/// MessageLogging for <see cref="Conventions.Translators.FindResultUsagesTranslator"/>.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("RCMD")]
public static partial class FindResultUsagesTranslatorLog<T>
{
    /// <summary>Trace: the scan for methods that return a result is starting.</summary>
    [MessageLogging(EventId = 11043, Level = LogLevel.Trace,
        Message = "FindResultUsagesTranslator scanning (projectFilter='{projectFilter}')")]
    public static partial IGenericMessage Scanning(ILogger<T> logger, string projectFilter);

    /// <summary>Information: the scan completed.</summary>
    [MessageLogging(EventId = 11044, Level = LogLevel.Information,
        Message = "FindResultUsagesTranslator found {count} method(s) returning a result")]
    public static partial IGenericMessage Found(ILogger<T> logger, int count);
}
