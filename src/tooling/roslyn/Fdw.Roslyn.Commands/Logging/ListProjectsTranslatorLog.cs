using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Roslyn.Commands.Logging;

/// <summary>
/// MessageLogging for <see cref="Projects.Translators.ListProjectsTranslator"/>.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("RCMD")]
public static partial class ListProjectsTranslatorLog<T>
{
    /// <summary>Trace: project listing starting.</summary>
    [MessageLogging(EventId = 11110, Level = LogLevel.Trace,
        Message = "ListProjectsTranslator listing projects in the solution")]
    public static partial IGenericMessage Listing(ILogger<T> logger);

    /// <summary>Information: listing completed.</summary>
    [MessageLogging(EventId = 11111, Level = LogLevel.Information,
        Message = "ListProjectsTranslator found {count} project(s)")]
    public static partial IGenericMessage Listed(ILogger<T> logger, int count);
}
