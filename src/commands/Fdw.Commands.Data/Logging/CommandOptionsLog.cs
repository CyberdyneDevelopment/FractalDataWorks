using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Commands.Data.Logging;

/// <summary>
/// MessageLogging for a command's options that are not about one kind of write. Each kind's reasons have their own messages: an upsert's in
/// <see cref="UpsertOptionsLog{T}"/>, a bulk update's in <see cref="BulkUpdateOptionsLog{T}"/> (FDW-6637), a soft delete's in
/// <see cref="SoftDeleteOptionsLog{T}"/> and a bulk delete's in <see cref="BulkDeleteOptionsLog{T}"/> (FDW-6952).
/// </summary>
/// <remarks>
/// Why messages and not words: a problem reader is chained (the options' own problem, then the translator's), and a chain
/// of words reads as a fallback; a chain of messages is a chain of failures, and the caller hands the one it gets to the
/// failure it returns (FDW-3580).
/// </remarks>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("CMDDATA")]
public static partial class CommandOptionsLog<T>
{
    /// <summary>Logs a write that reports its unmatched keys with a sample size below zero (FDW-4988).</summary>
    [MessageLogging(EventId = 62027, Level = LogLevel.Error,
        Message = "Command '{commandType}' asks for {sample} unmatched key(s); a sample is at least 0 (0 answers only the count)")]
    public static partial IGenericMessage UnmatchedKeySampleNegative(ILogger<T> logger, string commandType, int sample);
}
