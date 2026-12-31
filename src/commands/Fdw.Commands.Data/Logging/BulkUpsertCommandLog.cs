using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Commands.Data.Logging;

/// <summary>
/// MessageLogging for <see cref="BulkUpsertCommand{T}"/> construction.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("CMDDATA")]
public static partial class BulkUpsertCommandLog<T>
{
    /// <summary>Traces a bulk upsert command being constructed.</summary>
    [MessageLogging(EventId = 11012, Level = LogLevel.Trace,
        Message = "[BulkUpsertCommand] Created for entity type '{entityType}'")]
    public static partial IGenericMessage CommandCreated(ILogger<T> logger, string entityType);
}
