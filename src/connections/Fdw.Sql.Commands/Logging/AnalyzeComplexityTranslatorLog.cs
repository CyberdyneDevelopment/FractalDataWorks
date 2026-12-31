using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Sql.Commands.Logging;

/// <summary>Message logging for <see cref="Fdw.Sql.Commands.Analysis.Translators.AnalyzeComplexityTranslator"/>.</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("SQL")]
public static partial class AnalyzeComplexityTranslatorLog<T>
{
    /// <summary>Logs translator entry.</summary>
    [MessageLogging(
        EventId = 11000,
        Level = LogLevel.Trace,
        Message = "AnalyzeComplexityTranslator translating {commandType}")]
    public static partial IGenericMessage Translating(
        ILogger<T> logger,
        string commandType);

    /// <summary>Logs that the translator is registered but its implementation is not yet written.</summary>
    [MessageLogging(
        EventId = 90005,
        Level = LogLevel.Error,
        Message = "AnalyzeComplexityTranslator for {commandType} is registered but not yet implemented")]
    public static partial IGenericMessage NotYetImplemented(
        ILogger<T> logger,
        string commandType);
}
