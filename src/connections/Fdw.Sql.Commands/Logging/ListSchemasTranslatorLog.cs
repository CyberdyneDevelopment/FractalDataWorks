using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Sql.Commands.Logging;

/// <summary>Message logging for <see cref="Fdw.Sql.Commands.Project.Translators.ListSchemasTranslator"/>.</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("SQL")]
public static partial class ListSchemasTranslatorLog<T>
{
    /// <summary>Logs translator entry.</summary>
    [MessageLogging(
        EventId = 11030,
        Level = LogLevel.Trace,
        Message = "ListSchemasTranslator translating ListSchemasCommand")]
    public static partial IGenericMessage Translating(
        ILogger<T> logger);

    /// <summary>Logs completion with the number of schemas returned.</summary>
    [MessageLogging(
        EventId = 13003,
        Level = LogLevel.Information,
        Message = "ListSchemasTranslator found {count} schema(s)")]
    public static partial IGenericMessage SchemasFound(
        ILogger<T> logger,
        int count);
}
