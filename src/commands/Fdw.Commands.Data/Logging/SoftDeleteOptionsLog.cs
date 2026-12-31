using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Commands.Data.Logging;

/// <summary>
/// MessageLogging for the reasons a soft delete's options are refused (FDW-6952): one coded message per reason, in the Validation band, so a caller
/// and a log reader can tell the reasons apart. The options' own check and their mode's answer 22080-22095; a connection's check of the options
/// against its target answers 22096-22104.
/// EventId range: 22080-22104.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("CMDDATA")]
public static partial class SoftDeleteOptionsLog<T>
{
    /// <summary>Logs a soft delete whose deleted-flag column has no name.</summary>
    [MessageLogging(EventId = 22080, Level = LogLevel.Error,
        Message = "The soft delete gives no deleted-flag column; a soft delete gives the column that marks a row deleted")]
    public static partial IGenericMessage FlagColumnUnnamed(ILogger<T> logger);

    /// <summary>Logs a deleted-at column that is given but blank.</summary>
    [MessageLogging(EventId = 22081, Level = LogLevel.Error,
        Message = "The soft delete's deleted-at column is blank; it is given a name or left out")]
    public static partial IGenericMessage DeletedAtColumnBlank(ILogger<T> logger);

    /// <summary>Logs a mode that is not one of the soft-delete modes.</summary>
    [MessageLogging(EventId = 22082, Level = LogLevel.Error,
        Message = "'{mode}' is not a soft-delete mode")]
    public static partial IGenericMessage ModeUnknown(ILogger<T> logger, string mode);

    /// <summary>Logs a marker on a mode that selects its rows some other way.</summary>
    [MessageLogging(EventId = 22083, Level = LogLevel.Error,
        Message = "The {mode} soft delete takes no marker")]
    public static partial IGenericMessage MarkerNotTaken(ILogger<T> logger, string mode);

    /// <summary>Logs a source set on a mode that flags no keys absent from one.</summary>
    [MessageLogging(EventId = 22084, Level = LogLevel.Error,
        Message = "The {mode} soft delete takes no source set")]
    public static partial IGenericMessage SourceSetNotTaken(ILogger<T> logger, string mode);

    /// <summary>Logs a stage on an absent-from-source soft delete, which compares with a source set.</summary>
    [MessageLogging(EventId = 22085, Level = LogLevel.Error,
        Message = "The AbsentFromSource soft delete takes a source set, not a stage")]
    public static partial IGenericMessage StageNotTaken(ILogger<T> logger);

    /// <summary>Logs a source set on an absent-from-stage soft delete, which compares with a stage.</summary>
    [MessageLogging(EventId = 22086, Level = LogLevel.Error,
        Message = "The AbsentFromStage soft delete takes a stage, not a source set")]
    public static partial IGenericMessage SourceSetGivenForStage(ILogger<T> logger);

    /// <summary>Logs an absent-from-source soft delete with no source set.</summary>
    [MessageLogging(EventId = 22087, Level = LogLevel.Error,
        Message = "The AbsentFromSource soft delete gives no source set to compare against")]
    public static partial IGenericMessage SourceSetMissing(ILogger<T> logger);

    /// <summary>Logs a source set with no key column.</summary>
    [MessageLogging(EventId = 22088, Level = LogLevel.Error,
        Message = "The soft delete's source set gives no key column; it gives at least one")]
    public static partial IGenericMessage SourceSetKeysMissing(ILogger<T> logger);

    /// <summary>Logs an absent-from-stage soft delete with no stage.</summary>
    [MessageLogging(EventId = 22089, Level = LogLevel.Error,
        Message = "The AbsentFromStage soft delete gives no stage")]
    public static partial IGenericMessage StageMissing(ILogger<T> logger);

    /// <summary>Logs a stage with no container.</summary>
    [MessageLogging(EventId = 22090, Level = LogLevel.Error,
        Message = "The AbsentFromStage soft delete gives no stage container")]
    public static partial IGenericMessage StageContainerMissing(ILogger<T> logger);

    /// <summary>Logs a stage with no stage key column.</summary>
    [MessageLogging(EventId = 22091, Level = LogLevel.Error,
        Message = "The AbsentFromStage soft delete gives no stage key column")]
    public static partial IGenericMessage StageKeyColumnUnnamed(ILogger<T> logger);

    /// <summary>Logs a stage with no stage key, the value that tells this load's rows apart.</summary>
    [MessageLogging(EventId = 22092, Level = LogLevel.Error,
        Message = "The AbsentFromStage soft delete states no stage key")]
    public static partial IGenericMessage StageKeyMissing(ILogger<T> logger);

    /// <summary>Logs a staged key set with no key column, or a blank one.</summary>
    [MessageLogging(EventId = 22093, Level = LogLevel.Error,
        Message = "The soft delete's staged key set gives no key column, or a blank one; it gives at least one, none blank")]
    public static partial IGenericMessage StagedKeysMissing(ILogger<T> logger);

    /// <summary>Logs a stage that states fewer than one staged row, which would make every target row look gone.</summary>
    [MessageLogging(EventId = 22094, Level = LogLevel.Error,
        Message = "The AbsentFromStage soft delete states {expected} staged row(s); it states at least one")]
    public static partial IGenericMessage StagedRowsMissing(ILogger<T> logger, long expected);

    /// <summary>Logs a marker-matches soft delete with no marker, or a marker with no column or no value.</summary>
    [MessageLogging(EventId = 22095, Level = LogLevel.Error,
        Message = "The MarkerMatches soft delete gives no marker column and marker value; it gives both")]
    public static partial IGenericMessage MarkerIncomplete(ILogger<T> logger);

    /// <summary>Logs a soft-delete column the target container does not declare.</summary>
    [MessageLogging(EventId = 22096, Level = LogLevel.Error,
        Message = "The soft delete gives column '{column}', which container {container} does not declare")]
    public static partial IGenericMessage ColumnNotDeclared(ILogger<T> logger, string container, string column);

    /// <summary>Logs a soft-delete column the database computes.</summary>
    [MessageLogging(EventId = 22097, Level = LogLevel.Error,
        Message = "Column '{column}' is computed by the database and cannot be a soft-delete column")]
    public static partial IGenericMessage ColumnComputed(ILogger<T> logger, string column);

    /// <summary>Logs a deleted-flag column that is an identity column.</summary>
    [MessageLogging(EventId = 22098, Level = LogLevel.Error,
        Message = "Column '{column}' is an identity column and cannot be the deleted-flag column")]
    public static partial IGenericMessage FlagColumnIsIdentity(ILogger<T> logger, string column);

    /// <summary>Logs an update that carries a soft delete by absent keys, which only a delete can run.</summary>
    [MessageLogging(EventId = 22099, Level = LogLevel.Error,
        Message = "An update flags rows by its filter; a soft delete by the keys absent from a set belongs to a delete")]
    public static partial IGenericMessage AbsentSetOnUpdate(ILogger<T> logger);

    /// <summary>Logs a soft delete by absent keys on a kind that cannot stage the keys to compare against.</summary>
    [MessageLogging(EventId = 22100, Level = LogLevel.Error,
        Message = "Flagging the keys absent from a set is not supported by the {dialect} dialect")]
    public static partial IGenericMessage AbsentSetNotSupported(ILogger<T> logger, string dialect);

    /// <summary>Logs a soft-delete column name that is not safe to quote (SQL Server).</summary>
    [MessageLogging(EventId = 22101, Level = LogLevel.Error,
        Message = "The soft delete gives column '{column}', which is not a safe column name (letters, digits and underscores only)")]
    public static partial IGenericMessage ColumnNameUnsafe(ILogger<T> logger, string column);

    /// <summary>Logs a stage container that is not a database table (SQL Server).</summary>
    [MessageLogging(EventId = 22102, Level = LogLevel.Error,
        Message = "The stage container {stage} is not a database table")]
    public static partial IGenericMessage StageNotTable(ILogger<T> logger, string stage);

    /// <summary>Logs a stage column name that is not safe to quote (SQL Server).</summary>
    [MessageLogging(EventId = 22103, Level = LogLevel.Error,
        Message = "The soft delete gives column '{column}' of the stage container {stage}, which is not a safe column name (letters, digits and underscores only)")]
    public static partial IGenericMessage StageColumnNameUnsafe(ILogger<T> logger, string stage, string column);

    /// <summary>Logs a key or stage key column the stage container does not declare (SQL Server).</summary>
    [MessageLogging(EventId = 22104, Level = LogLevel.Error,
        Message = "The soft delete gives column '{column}', which the stage container {stage} does not declare")]
    public static partial IGenericMessage StageColumnNotDeclared(ILogger<T> logger, string stage, string column);
}
