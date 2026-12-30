using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Roslyn.Commands.Logging;

/// <summary>
/// MessageLogging for <see cref="Navigation.Translators.FindMembersTranslator"/>.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("RCMD")]
public static partial class FindMembersTranslatorLog<T>
{
    /// <summary>Trace: member lookup starting.</summary>
    [MessageLogging(EventId = 11092, Level = LogLevel.Trace,
        Message = "FindMembersTranslator finding members at '{filePath}' {line}:{column} (includeInherited={includeInherited})")]
    public static partial IGenericMessage Finding(ILogger<T> logger, string filePath, int line, int column, bool includeInherited);

    /// <summary>Error: the target document was not found in the solution.</summary>
    /// <remarks>Mirrors <c>RoslynResultCodes.DocumentNotFound</c> (31001).</remarks>
    [MessageLogging(EventId = 31001, Level = LogLevel.Error,
        Message = "FindMembersTranslator: document not found at '{filePath}'")]
    public static partial IGenericMessage DocumentNotFound(ILogger<T> logger, string filePath);

    /// <summary>Error: the document id resolved but the document could not be loaded.</summary>
    /// <remarks>Mirrors <c>RoslynResultCodes.FailedToLoadDocument</c> (91009).</remarks>
    [MessageLogging(EventId = 91009, Level = LogLevel.Error,
        Message = "FindMembersTranslator: failed to load document at '{filePath}'")]
    public static partial IGenericMessage FailedToLoadDocument(ILogger<T> logger, string filePath);

    /// <summary>Error: the semantic model or syntax root could not be obtained.</summary>
    /// <remarks>Mirrors <c>RoslynResultCodes.FailedToAnalyzeDocument</c> (91003).</remarks>
    [MessageLogging(EventId = 91003, Level = LogLevel.Error,
        Message = "FindMembersTranslator: failed to analyze document '{filePath}'")]
    public static partial IGenericMessage FailedToAnalyzeDocument(ILogger<T> logger, string filePath);

    /// <summary>Error: the request names a member kind that is not one of the kinds a listing filters by; it is refused.</summary>
    /// <remarks>Mirrors <c>RoslynResultCodes.MemberKindNotKnown</c> (21029).</remarks>
    [MessageLogging(EventId = 21029, Level = LogLevel.Error,
        Message = "FindMembersTranslator: '{memberKind}' is not a member kind; use one of: {accepted}")]
    public static partial IGenericMessage MemberKindNotKnown(ILogger<T> logger, string memberKind, string accepted);

    /// <summary>Error: the request names a symbol kind that no member of a type has; it is refused.</summary>
    /// <remarks>Mirrors <c>RoslynResultCodes.MemberKindNotAMember</c> (21030).</remarks>
    [MessageLogging(EventId = 21030, Level = LogLevel.Error,
        Message = "FindMembersTranslator: '{memberKind}' is a symbol kind that no member of a type has; use one of: {accepted}")]
    public static partial IGenericMessage MemberKindNotAMember(ILogger<T> logger, string memberKind, string accepted);

    /// <summary>Error: the symbol at the given position is not a named type.</summary>
    /// <remarks>Mirrors <c>RoslynResultCodes.SymbolNotType</c> (21021).</remarks>
    [MessageLogging(EventId = 21021, Level = LogLevel.Error,
        Message = "FindMembersTranslator: symbol at {line}:{column} in '{filePath}' is not a type")]
    public static partial IGenericMessage SymbolNotType(ILogger<T> logger, string filePath, int line, int column);

    /// <summary>Information: the lookup completed.</summary>
    [MessageLogging(EventId = 11093, Level = LogLevel.Information,
        Message = "FindMembersTranslator found {count} member(s) in '{typeName}'")]
    public static partial IGenericMessage Found(ILogger<T> logger, string typeName, int count);
}
