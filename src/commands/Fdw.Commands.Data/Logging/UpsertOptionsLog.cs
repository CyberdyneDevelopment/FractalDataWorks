using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Commands.Data.Logging;

/// <summary>
/// MessageLogging for the reasons an upsert's options are refused (FDW-6637): one coded message per reason, in the Validation band, so a caller
/// and a log reader can tell the reasons apart. The options' own check answers 22050-22060; a connection's check of the options against its
/// target answers 22061-22068.
/// EventId range: 22050-22068.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("CMDDATA")]
public static partial class UpsertOptionsLog<T>
{
    /// <summary>Logs an upsert that names no key column.</summary>
    [MessageLogging(EventId = 22050, Level = LogLevel.Error,
        Message = "The upsert names no key column; an upsert names at least one")]
    public static partial IGenericMessage KeyColumnsMissing(ILogger<T> logger);

    /// <summary>Logs an upsert that names no write column.</summary>
    [MessageLogging(EventId = 22051, Level = LogLevel.Error,
        Message = "The upsert names no write column; an upsert names at least one")]
    public static partial IGenericMessage WriteColumnsMissing(ILogger<T> logger);

    /// <summary>Logs an upsert that lists a column twice in its key, compare or write columns.</summary>
    [MessageLogging(EventId = 22052, Level = LogLevel.Error,
        Message = "The upsert lists a column twice in its key, compare or write columns")]
    public static partial IGenericMessage ColumnListedTwice(ILogger<T> logger);

    /// <summary>Logs a key or compare column that is not one of the write columns.</summary>
    [MessageLogging(EventId = 22053, Level = LogLevel.Error,
        Message = "The upsert's key or compare column '{column}' is not one of its write columns")]
    public static partial IGenericMessage MatchColumnNotWritten(ILogger<T> logger, string column);

    /// <summary>Logs versioning that leaves its effective-from, effective-to or given current-flag column unnamed.</summary>
    [MessageLogging(EventId = 22054, Level = LogLevel.Error,
        Message = "The upsert's versioning names an effective-from column, an effective-to column and, when given, a current-flag column; one is empty")]
    public static partial IGenericMessage VersioningColumnUnnamed(ILogger<T> logger);

    /// <summary>Logs versioning whose effective-from, effective-to and current-flag columns are not different columns.</summary>
    [MessageLogging(EventId = 22055, Level = LogLevel.Error,
        Message = "The upsert's versioning needs different effective-from, effective-to and current-flag columns")]
    public static partial IGenericMessage VersioningColumnsNotDistinct(ILogger<T> logger);

    /// <summary>Logs a versioning column that is also a write column.</summary>
    [MessageLogging(EventId = 22056, Level = LogLevel.Error,
        Message = "The upsert writes column '{column}', which belongs to its versioning")]
    public static partial IGenericMessage VersioningColumnWritten(ILogger<T> logger, string column);

    /// <summary>Logs an insert-only rule without a marker column or a marker value.</summary>
    [MessageLogging(EventId = 22057, Level = LogLevel.Error,
        Message = "The upsert's insert-only rule names a marker column and a marker value; one is missing")]
    public static partial IGenericMessage InsertOnlyRuleIncomplete(ILogger<T> logger);

    /// <summary>Logs a value-source column that is also a write column.</summary>
    [MessageLogging(EventId = 22058, Level = LogLevel.Error,
        Message = "The upsert's column '{column}' is both a write column and a value-source column")]
    public static partial IGenericMessage ValueSourceColumnWritten(ILogger<T> logger, string column);

    /// <summary>Logs a column with more than one value source.</summary>
    [MessageLogging(EventId = 22059, Level = LogLevel.Error,
        Message = "The upsert's column '{column}' has more than one value source")]
    public static partial IGenericMessage ValueSourceRepeated(ILogger<T> logger, string column);

    /// <summary>Logs a value source on a connection kind whose upsert renders none.</summary>
    [MessageLogging(EventId = 22061, Level = LogLevel.Error,
        Message = "The {kind} upsert writes the rows it is given; a value the database supplies (column '{column}') is not rendered on this kind")]
    public static partial IGenericMessage ValueSourcesNotRenderedOnKind(ILogger<T> logger, string kind, string column);

    /// <summary>Logs a column the target container does not declare.</summary>
    [MessageLogging(EventId = 22062, Level = LogLevel.Error,
        Message = "The upsert names column '{column}', which container {container} does not declare")]
    public static partial IGenericMessage ColumnNotDeclared(ILogger<T> logger, string container, string column);

    /// <summary>Logs a compare column that is also a key column.</summary>
    [MessageLogging(EventId = 22063, Level = LogLevel.Error,
        Message = "The upsert's compare column '{column}' is also a key column")]
    public static partial IGenericMessage CompareColumnIsKey(ILogger<T> logger, string column);

    /// <summary>Logs a key or compare column the database computes.</summary>
    [MessageLogging(EventId = 22064, Level = LogLevel.Error,
        Message = "The upsert's column '{column}' is computed by the database and cannot be a key or compare column")]
    public static partial IGenericMessage MatchColumnComputed(ILogger<T> logger, string column);

    /// <summary>Logs a compare column the database numbers itself.</summary>
    [MessageLogging(EventId = 22065, Level = LogLevel.Error,
        Message = "The upsert's compare column '{column}' is an identity column")]
    public static partial IGenericMessage CompareColumnIsIdentity(ILogger<T> logger, string column);

    /// <summary>Logs a column name the connection cannot quote safely.</summary>
    [MessageLogging(EventId = 22066, Level = LogLevel.Error,
        Message = "The upsert names column '{column}', which is not a safe column name (letters, digits and underscores only)")]
    public static partial IGenericMessage ColumnNameUnsafe(ILogger<T> logger, string column);

    /// <summary>Logs a value source the connection cannot render.</summary>
    [MessageLogging(EventId = 22067, Level = LogLevel.Error,
        Message = "The upsert's value source for column '{column}' cannot be rendered")]
    public static partial IGenericMessage ValueSourceNotRendered(ILogger<T> logger, string column);

    /// <summary>Logs a sequence value source ordered by a column that is not written.</summary>
    [MessageLogging(EventId = 22068, Level = LogLevel.Error,
        Message = "The upsert's sequence for column '{column}' orders by a column that is not a write column")]
    public static partial IGenericMessage SequenceOrdersByUnwrittenColumn(ILogger<T> logger, string column);
}
