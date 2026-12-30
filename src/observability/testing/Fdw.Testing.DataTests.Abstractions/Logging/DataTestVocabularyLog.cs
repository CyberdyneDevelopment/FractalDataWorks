using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.DataTests.Abstractions.Logging;

/// <summary>
/// The registration check of the data test keywords (FDW-9686). A keyword that cannot be read as declared stops the host: each of these is
/// Critical, and the vocabulary is not built.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATATEST")]
internal static partial class DataTestVocabularyLog<T>
{
    /// <summary>Logs a vocabulary with no keywords.</summary>
    [MessageLogging(EventId = 61001, Level = LogLevel.Critical,
        Message = "No data test keyword is declared, so no step can be read")]
    internal static partial IGenericMessage NoKeywords(ILogger<T> logger);

    /// <summary>Logs a keyword that states no word in any language.</summary>
    [MessageLogging(EventId = 61002, Level = LogLevel.Critical,
        Message = "The data test keyword '{keyword}' states no word in any language, so no step can begin with it")]
    internal static partial IGenericMessage KeywordHasNoWords(ILogger<T> logger, string keyword);

    /// <summary>Logs a language Gherkin does not know.</summary>
    [MessageLogging(EventId = 61003, Level = LogLevel.Critical,
        Message = "The data test keyword '{keyword}' states words in language '{language}', which Gherkin does not know ({reason})")]
    internal static partial IGenericMessage LanguageUnknown(ILogger<T> logger, string keyword, string language, string reason);

    /// <summary>Logs an empty word.</summary>
    [MessageLogging(EventId = 61004, Level = LogLevel.Critical,
        Message = "The data test keyword '{keyword}' states an empty word in language '{language}'")]
    internal static partial IGenericMessage WordEmpty(ILogger<T> logger, string keyword, string language);

    /// <summary>Logs a word two keywords state.</summary>
    [MessageLogging(EventId = 61005, Level = LogLevel.Critical,
        Message = "The data test keywords '{keyword}' and '{other}' both state the word '{word}' in language '{language}'")]
    internal static partial IGenericMessage WordCollides(ILogger<T> logger, string keyword, string other, string word, string language);

    /// <summary>Logs a word that is one of Gherkin's structural words.</summary>
    [MessageLogging(EventId = 61006, Level = LogLevel.Critical,
        Message = "The data test keyword '{keyword}' states the word '{word}', which is Gherkin's {structure} word in language '{language}'")]
    internal static partial IGenericMessage WordIsStructural(ILogger<T> logger, string keyword, string word, string structure, string language);

    /// <summary>Logs a phrase that cannot be read as declared.</summary>
    [MessageLogging(EventId = 61007, Level = LogLevel.Critical,
        Message = "The phrase {pattern} of data test keyword '{keyword}' cannot be read: {problem}")]
    internal static partial IGenericMessage PhraseUnreadable(ILogger<T> logger, string keyword, string pattern, string problem);

    /// <summary>Logs a keyword that reads its own steps and has no phrase to read them by.</summary>
    [MessageLogging(EventId = 61008, Level = LogLevel.Critical,
        Message = "The data test keyword '{keyword}' has the role '{role}' and no phrase, so it reads no step")]
    internal static partial IGenericMessage KeywordHasNoPhrases(ILogger<T> logger, string keyword, string role);

    /// <summary>Logs the vocabulary built, on the ordinary path.</summary>
    [MessageLogging(EventId = 11001, Level = LogLevel.Trace,
        Message = "Data test vocabulary built: {count} keywords in languages {languages}")]
    internal static partial IGenericMessage VocabularyBuilt(ILogger<T> logger, int count, string languages);
}
