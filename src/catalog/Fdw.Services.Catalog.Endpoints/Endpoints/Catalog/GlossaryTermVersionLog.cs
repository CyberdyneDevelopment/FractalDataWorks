using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Catalog.Endpoints;

/// <summary>
/// MessageLogging for the versions of a glossary term held at places (FDW-2331).
/// EventId ranges: 12740-12742 (done), 22742-22747 (a version whose text is not acceptable, one per reason, 400; FDW-6637), 32740 and 32742 (not found, 404).
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("CATALOG")]
public static partial class GlossaryTermVersionLog<T>
{
    /// <summary>Logs that the versions of a term were listed.</summary>
    [MessageLogging(EventId = 12740, Level = LogLevel.Debug, Message = "Glossary term '{term}' has {count} versions at or above {place}")]
    public static partial IGenericMessage Listed(ILogger<T> logger, string term, int count, string place);

    /// <summary>Logs that a version of a term was saved at a place.</summary>
    [MessageLogging(EventId = 12741, Level = LogLevel.Information, Message = "A version of glossary term '{term}' was saved at {place}")]
    public static partial IGenericMessage Saved(ILogger<T> logger, string term, string place);

    /// <summary>Logs that a version of a term was deleted from a place.</summary>
    [MessageLogging(EventId = 12742, Level = LogLevel.Information, Message = "The version of glossary term '{term}' at {place} was deleted")]
    public static partial IGenericMessage Deleted(ILogger<T> logger, string term, string place);

    /// <summary>Logs a version with no definition.</summary>
    [MessageLogging(EventId = 22742, Level = LogLevel.Warning, Message = "The version of glossary term '{term}' was refused: the definition is empty")]
    public static partial IGenericMessage DefinitionEmpty(ILogger<T> logger, string term);

    /// <summary>Logs a version whose definition is longer than is kept.</summary>
    [MessageLogging(EventId = 22743, Level = LogLevel.Warning,
        Message = "The version of glossary term '{term}' was refused: the definition is {length} characters; at most {limit} are kept")]
    public static partial IGenericMessage DefinitionTooLong(ILogger<T> logger, string term, int length, int limit);

    /// <summary>Logs a version with no owner.</summary>
    [MessageLogging(EventId = 22744, Level = LogLevel.Warning, Message = "The version of glossary term '{term}' was refused: the owner is empty")]
    public static partial IGenericMessage OwnerEmpty(ILogger<T> logger, string term);

    /// <summary>Logs a version whose owner is longer than is kept.</summary>
    [MessageLogging(EventId = 22745, Level = LogLevel.Warning,
        Message = "The version of glossary term '{term}' was refused: the owner is {length} characters; at most {limit} are kept")]
    public static partial IGenericMessage OwnerTooLong(ILogger<T> logger, string term, int length, int limit);

    /// <summary>Logs a version whose formula is longer than is kept.</summary>
    [MessageLogging(EventId = 22746, Level = LogLevel.Warning,
        Message = "The version of glossary term '{term}' was refused: the formula is {length} characters; at most {limit} are kept")]
    public static partial IGenericMessage FormulaTooLong(ILogger<T> logger, string term, int length, int limit);

    /// <summary>Logs a version whose steward is longer than is kept.</summary>
    [MessageLogging(EventId = 22747, Level = LogLevel.Warning,
        Message = "The version of glossary term '{term}' was refused: the steward is {length} characters; at most {limit} are kept")]
    public static partial IGenericMessage StewardTooLong(ILogger<T> logger, string term, int length, int limit);

    /// <summary>Logs a term that does not exist.</summary>
    [MessageLogging(EventId = 32740, Level = LogLevel.Warning, Message = "There is no glossary term '{term}'")]
    public static partial IGenericMessage TermNotFound(ILogger<T> logger, string term);

    /// <summary>Logs a version that does not exist.</summary>
    [MessageLogging(EventId = 32742, Level = LogLevel.Warning, Message = "Glossary term '{term}' has no version at {place}")]
    public static partial IGenericMessage VersionNotFound(ILogger<T> logger, string term, string place);
}
