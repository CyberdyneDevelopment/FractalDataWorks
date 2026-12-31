using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Testing.DataTests.Abstractions.Logging;

/// <summary>
/// Reading a data test feature (FDW-9686): a feature that cannot be read at all, and the reasons a step is Undefined that are not its grammar's.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("DATATEST")]
internal static partial class DataTestReaderLog<T>
{
    /// <summary>Logs a feature in a language no keyword states words for.</summary>
    [MessageLogging(EventId = 21101, Level = LogLevel.Warning,
        Message = "The data test '{uri}' is in language '{language}', and the keywords state words only in {languages}",
        ClientMessage = "The data test '{uri}' is in language '{language}', and the keywords state words only in {languages}")]
    internal static partial IGenericMessage LanguageNotRead(ILogger<T> logger, string uri, string language, string languages);

    /// <summary>Logs a feature text that is not Gherkin.</summary>
    [MessageLogging(EventId = 21102, Level = LogLevel.Warning,
        Message = "The data test '{uri}' is not Gherkin: {errors}",
        ClientMessage = "The data test '{uri}' is not Gherkin: {errors}")]
    internal static partial IGenericMessage NotGherkin(ILogger<T> logger, string uri, string errors);

    /// <summary>Logs a feature text with no Feature.</summary>
    [MessageLogging(EventId = 21103, Level = LogLevel.Warning,
        Message = "The data test '{uri}' holds no Feature",
        ClientMessage = "The data test '{uri}' holds no Feature")]
    internal static partial IGenericMessage NoFeature(ILogger<T> logger, string uri);

    /// <summary>Logs a step whose first word no keyword reads.</summary>
    [MessageLogging(EventId = 21104, Level = LogLevel.Warning,
        Message = "No keyword reads '{word}' in language '{language}'",
        ClientMessage = "No keyword reads '{word}' in language '{language}'")]
    internal static partial IGenericMessage NoKeywordReads(ILogger<T> logger, string word, string language);

    /// <summary>Logs a conjunction with no step before it whose keyword it can take.</summary>
    [MessageLogging(EventId = 21105, Level = LogLevel.Warning,
        Message = "'{word}' continues the step before it, and no step before it was read by a keyword",
        ClientMessage = "'{word}' continues the step before it, and no step before it was read by a keyword")]
    internal static partial IGenericMessage NoPredecessor(ILogger<T> logger, string word);

    /// <summary>Logs a feature read, on the ordinary path.</summary>
    [MessageLogging(EventId = 11101, Level = LogLevel.Trace,
        Message = "Data test '{uri}' read: {pickles} scenarios, {steps} steps, {undefined} Undefined")]
    internal static partial IGenericMessage FeatureRead(ILogger<T> logger, string uri, int pickles, int steps, int undefined);
}
