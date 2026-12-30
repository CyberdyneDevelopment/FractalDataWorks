using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Roslyn.Commands.Logging;

/// <summary>
/// MessageLogging for <see cref="Search.Translators.SearchTextTranslator"/>.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("RCMD")]
public static partial class SearchTextTranslatorLog<T>
{
    /// <summary>Trace: full-text search starting.</summary>
    [MessageLogging(EventId = 11155, Level = LogLevel.Trace,
        Message = "SearchTextTranslator searching for pattern '{pattern}' (isRegex={isRegex}, caseSensitive={caseSensitive}, maxResults={maxResults})")]
    public static partial IGenericMessage Searching(ILogger<T> logger, string pattern, bool isRegex, bool caseSensitive, int maxResults);

    /// <summary>Error: Pattern was not supplied.</summary>
    /// <remarks>Mirrors <c>RoslynResultCodes.PatternRequired</c> (21009).</remarks>
    [MessageLogging(EventId = 21009, Level = LogLevel.Error,
        Message = "SearchTextTranslator: Pattern is required")]
    public static partial IGenericMessage PatternRequired(ILogger<T> logger);

    /// <summary>Error: the supplied regex pattern failed to compile.</summary>
    /// <remarks>Mirrors <c>RoslynResultCodes.InvalidRegexPattern</c> (20001).</remarks>
    [MessageLogging(EventId = 20001, Level = LogLevel.Error,
        Message = "SearchTextTranslator: invalid regex pattern '{pattern}' — {errorMessage}")]
    public static partial IGenericMessage InvalidRegexPattern(ILogger<T> logger, string pattern, string errorMessage);

    /// <summary>Information: the search completed.</summary>
    [MessageLogging(EventId = 11156, Level = LogLevel.Information,
        Message = "SearchTextTranslator found {matchCount} match(es) in {fileCount} file(s)")]
    public static partial IGenericMessage Found(ILogger<T> logger, int matchCount, int fileCount);
}
