using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Commands.Data.Logging;

/// <summary>
/// MessageLogging for the reasons a bulk update's options are refused (FDW-6637): one coded message per reason, in the Validation band. The
/// options' own check answers 22070-22073; a connection's check of the options against its target answers 22074-22076 (22076 added by
/// FDW-6952).
/// EventId range: 22070-22076.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("CMDDATA")]
public static partial class BulkUpdateOptionsLog<T>
{
    /// <summary>Logs a bulk update that names no key column.</summary>
    [MessageLogging(EventId = 22070, Level = LogLevel.Error,
        Message = "The bulk update names no key column; a bulk update names at least one")]
    public static partial IGenericMessage KeyColumnsMissing(ILogger<T> logger);

    /// <summary>Logs a key or write column with no name.</summary>
    [MessageLogging(EventId = 22071, Level = LogLevel.Error,
        Message = "The bulk update lists a column with no name")]
    public static partial IGenericMessage ColumnUnnamed(ILogger<T> logger);

    /// <summary>Logs a column listed twice in the key or write columns.</summary>
    [MessageLogging(EventId = 22072, Level = LogLevel.Error,
        Message = "The bulk update lists a column twice in its key or write columns")]
    public static partial IGenericMessage ColumnListedTwice(ILogger<T> logger);

    /// <summary>Logs a bulk update whose write columns are all key columns, so it sets nothing.</summary>
    [MessageLogging(EventId = 22073, Level = LogLevel.Error,
        Message = "The bulk update sets nothing; it writes at least one column that is not a key column")]
    public static partial IGenericMessage NoColumnSet(ILogger<T> logger);

    /// <summary>Logs a column the target container does not declare.</summary>
    [MessageLogging(EventId = 22074, Level = LogLevel.Error,
        Message = "The bulk update names column '{column}', which container {container} does not declare")]
    public static partial IGenericMessage ColumnNotDeclared(ILogger<T> logger, string container, string column);

    /// <summary>Logs a set column the database numbers or computes.</summary>
    [MessageLogging(EventId = 22075, Level = LogLevel.Error,
        Message = "The bulk update sets column '{column}', which is numbered or computed by the database and cannot be written")]
    public static partial IGenericMessage ColumnNotSettable(ILogger<T> logger, string column);

    /// <summary>Logs a column name that is not safe to quote (SQL Server).</summary>
    [MessageLogging(EventId = 22076, Level = LogLevel.Error,
        Message = "The bulk update gives column '{column}', which is not a safe column name (letters, digits and underscores only)")]
    public static partial IGenericMessage ColumnNameUnsafe(ILogger<T> logger, string column);
}
