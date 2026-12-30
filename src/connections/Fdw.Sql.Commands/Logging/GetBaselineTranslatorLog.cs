using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Sql.Commands.Logging;

/// <summary>Message logging for <see cref="Fdw.Sql.Commands.Workspace.Translators.GetBaselineTranslator"/>.</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("SQL")]
public static partial class GetBaselineTranslatorLog<T>
{
    /// <summary>Logs translator entry.</summary>
    [MessageLogging(
        EventId = 11048,
        Level = LogLevel.Trace,
        Message = "GetBaselineTranslator translating GetBaselineCommand")]
    public static partial IGenericMessage Translating(
        ILogger<T> logger);

    /// <summary>Logs whether a baseline is currently set.</summary>
    [MessageLogging(
        EventId = 12000,
        Level = LogLevel.Debug,
        Message = "GetBaselineTranslator: HasBaseline={hasBaseline}")]
    public static partial IGenericMessage BaselineState(
        ILogger<T> logger,
        bool hasBaseline);

    /// <summary>Logs completion with baseline status.</summary>
    [MessageLogging(
        EventId = 13006,
        Level = LogLevel.Information,
        Message = "GetBaselineTranslator: {message}")]
    public static partial IGenericMessage BaselineReturned(
        ILogger<T> logger,
        string message);
}
