using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Commands.Data.Logging;

/// <summary>
/// MessageLogging for the reasons a bulk delete's options are refused (FDW-6952): one coded message per reason, in the Validation band. The
/// options' own check answers 22110-22112; a connection's check of the options against its target answers 22113-22115.
/// EventId range: 22110-22115.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("CMDDATA")]
public static partial class BulkDeleteOptionsLog<T>
{
    /// <summary>Logs a bulk delete that gives no key column.</summary>
    [MessageLogging(EventId = 22110, Level = LogLevel.Error,
        Message = "The bulk delete gives no key column; a bulk delete gives at least one")]
    public static partial IGenericMessage KeyColumnsMissing(ILogger<T> logger);

    /// <summary>Logs a key column with no name.</summary>
    [MessageLogging(EventId = 22111, Level = LogLevel.Error,
        Message = "The bulk delete lists a key column with no name")]
    public static partial IGenericMessage KeyColumnUnnamed(ILogger<T> logger);

    /// <summary>Logs a key column listed twice.</summary>
    [MessageLogging(EventId = 22112, Level = LogLevel.Error,
        Message = "The bulk delete lists a key column twice")]
    public static partial IGenericMessage KeyColumnListedTwice(ILogger<T> logger);

    /// <summary>Logs a key column the target container does not declare.</summary>
    [MessageLogging(EventId = 22113, Level = LogLevel.Error,
        Message = "The bulk delete gives key column '{column}', which container {container} does not declare")]
    public static partial IGenericMessage ColumnNotDeclared(ILogger<T> logger, string container, string column);

    /// <summary>Logs a key column name that is not safe to quote (SQL Server).</summary>
    [MessageLogging(EventId = 22114, Level = LogLevel.Error,
        Message = "The bulk delete gives key column '{column}', which is not a safe column name (letters, digits and underscores only)")]
    public static partial IGenericMessage ColumnNameUnsafe(ILogger<T> logger, string column);

    /// <summary>Logs a bulk delete that carries a soft delete by absent keys, which is a delete with an absent-key set (SQL Server).</summary>
    [MessageLogging(EventId = 22115, Level = LogLevel.Error,
        Message = "Flagging the keys absent from a source set is a delete with an absent-key set, not a bulk delete")]
    public static partial IGenericMessage AbsentSetRefused(ILogger<T> logger);
}
