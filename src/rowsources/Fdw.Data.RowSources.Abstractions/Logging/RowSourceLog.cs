using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.RowSources.Abstractions.Logging;

/// <summary>
/// MessageLogging for row source operations.
/// EventId range: 8300-8399
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("ABSTRACTIONS2")]
public static partial class RowSourceLog<T>
{
    /// <summary>The number of <see cref="FormatChoiceNotStated"/>, so a caller that states the choices can tell this reason apart (FDW-4983).</summary>
    public const int FormatChoiceNotStatedId = 61006;

    /// <summary>The number of <see cref="FormatChoiceNotUsable"/>, so a caller that states the choices can tell this reason apart (FDW-4983).</summary>
    public const int FormatChoiceNotUsableId = 61007;

    // ======================================================================
    // Initialization (8300-8309)
    // ======================================================================

    /// <summary>
    /// Logs that a row source is initializing.
    /// </summary>
    [MessageLogging(
        EventId = 11000,
        Level = LogLevel.Debug,
        Message = "Initializing row source type '{sourceType}' with {fieldCount} fields")]
    public static partial IGenericMessage SourceInitializing(
        ILogger<T> logger,
        string sourceType,
        int fieldCount);

    /// <summary>
    /// Logs that a row source has been initialized.
    /// </summary>
    [MessageLogging(
        EventId = 11001,
        Level = LogLevel.Debug,
        Message = "Row source type '{sourceType}' initialized in {elapsedMs:F2}ms")]
    public static partial IGenericMessage SourceInitialized(
        ILogger<T> logger,
        string sourceType,
        double elapsedMs);

    /// <summary>
    /// Logs that a row mapper is initializing.
    /// </summary>
    [MessageLogging(
        EventId = 11002,
        Level = LogLevel.Debug,
        Message = "Initializing row mapper type '{mapperType}' with {fieldCount} fields")]
    public static partial IGenericMessage MapperInitializing(
        ILogger<T> logger,
        string mapperType,
        int fieldCount);

    /// <summary>
    /// Logs that a row mapper has been initialized.
    /// </summary>
    [MessageLogging(
        EventId = 11003,
        Level = LogLevel.Debug,
        Message = "Row mapper type '{mapperType}' initialized in {elapsedMs:F2}ms")]
    public static partial IGenericMessage MapperInitialized(
        ILogger<T> logger,
        string mapperType,
        double elapsedMs);

    // ======================================================================
    // Processing (8310-8319)
    // ======================================================================

    /// <summary>
    /// Logs periodic progress during row enumeration.
    /// </summary>
    [MessageLogging(
        EventId = 11004,
        Level = LogLevel.Information,
        Message = "Processed {rowCount} rows ({errorCount} errors) in {elapsedSec:F1}s ({rowsPerSec:F0} rows/sec)")]
    public static partial IGenericMessage EnumerationProgress(
        ILogger<T> logger,
        long rowCount,
        long errorCount,
        double elapsedSec,
        double rowsPerSec);

    /// <summary>
    /// Logs completion of row enumeration.
    /// </summary>
    [MessageLogging(
        EventId = 11005,
        Level = LogLevel.Information,
        Message = "Enumeration complete: {rowCount} rows ({errorCount} errors) in {elapsedSec:F2}s ({rowsPerSec:F0} rows/sec)")]
    public static partial IGenericMessage EnumerationComplete(
        ILogger<T> logger,
        long rowCount,
        long errorCount,
        double elapsedSec,
        double rowsPerSec);

    // ======================================================================
    // Errors (8320-8329)
    // ======================================================================

    /// <summary>
    /// Logs a row-level error that doesn't stop processing.
    /// </summary>
    [MessageLogging(
        EventId = 91000,
        Level = LogLevel.Warning,
        Message = "Row {rowNumber} error: {errorMessage}", ClientMessage = "Row {rowNumber} error")]
    public static partial IGenericMessage RowError(
        ILogger<T> logger,
        long rowNumber,
        string errorMessage);

    /// <summary>
    /// Logs that enumeration was aborted due to max errors exceeded.
    /// </summary>
    [MessageLogging(
        EventId = 91001,
        Level = LogLevel.Error,
        Message = "Enumeration aborted: exceeded max error count ({maxErrors}) at row {rowNumber}", ClientMessage = "Enumeration aborted: exceeded max error count ({maxErrors}) at row {rowNumber}")]
    public static partial IGenericMessage MaxErrorsExceeded(
        ILogger<T> logger,
        int maxErrors,
        long rowNumber);

    /// <summary>
    /// A JSON record could not be read: the document is malformed at that record (FDW-4971).
    /// </summary>
    [MessageLogging(
        EventId = 21000,
        Level = LogLevel.Error,
        Message = "JSON record {record} is malformed at line {line}, byte {position}: {reason}; the records before it were read", ClientMessage = "JSON record {record} is malformed at line {line}, byte {position}; the records before it were read")]
    public static partial IGenericMessage JsonRecordMalformed(
        ILogger<T> logger,
        long record,
        long? line,
        long? position,
        string reason);

    /// <summary>
    /// A field a record source read from its rows is a leaf: it has no child node of the name asked for (FDW-4911).
    /// </summary>
    [MessageLogging(
        EventId = 31001,
        Level = LogLevel.Warning,
        Message = "Field '{fieldName}' is a field of the rows read and has no child '{childName}'", ClientMessage = "Field '{fieldName}' is a field of the rows read and has no child '{childName}'")]
    public static partial IGenericMessage RecordFieldHasNoChild(
        ILogger<T> logger,
        string fieldName,
        string childName);

    /// <summary>
    /// Logs that a field was not found in the source.
    /// </summary>
    [MessageLogging(
        EventId = 31000,
        Level = LogLevel.Warning,
        Message = "Field '{fieldName}' not found in source - will be null for all rows", ClientMessage = "Field '{fieldName}' not found in source - will be null for all rows")]
    public static partial IGenericMessage FieldNotFound(
        ILogger<T> logger,
        string fieldName);

    /// <summary>
    /// Logs a type conversion error for a field value.
    /// </summary>
    [MessageLogging(
        EventId = 91002,
        Level = LogLevel.Warning,
        Message = "Type conversion error at row {rowNumber}, field '{fieldName}': {errorMessage}", ClientMessage = "Type conversion error at row {rowNumber}, field '{fieldName}'")]
    public static partial IGenericMessage ConversionError(
        ILogger<T> logger,
        long rowNumber,
        string fieldName,
        string errorMessage);

    // ======================================================================
    // Creation (8350-8359)
    // ======================================================================

    /// <summary>
    /// Logs that a cursor-backed record source was created over the given number of schema fields.
    /// Emitted once at construction; per-record projection is never logged (hot path).
    /// </summary>
    /// <param name="logger">The logger used to emit the log event.</param>
    /// <param name="sourceType">The concrete record-source type name.</param>
    /// <param name="fieldCount">The number of fields in the flyweight schema.</param>
    /// <returns>The structured <see cref="IGenericMessage"/> for the event.</returns>
    [MessageLogging(
        EventId = 11006,
        Level = LogLevel.Debug,
        Message = "record source '{sourceType}' created over {fieldCount} fields")]
    public static partial IGenericMessage RecordSourceCreated(
        ILogger<T> logger,
        string sourceType,
        int fieldCount);

    // ======================================================================
    // Source-specific (8330-8349)
    // ======================================================================

    /// <summary>
    /// Logs that XML parsing is starting.
    /// </summary>
    [MessageLogging(
        EventId = 11007,
        Level = LogLevel.Debug,
        Message = "Starting XML stream parsing with row element '{rowElement}'")]
    public static partial IGenericMessage XmlParsingStarted(
        ILogger<T> logger,
        string rowElement);

    /// <summary>
    /// Logs that JSON parsing is starting.
    /// </summary>
    [MessageLogging(
        EventId = 11008,
        Level = LogLevel.Debug,
        Message = "Starting JSON stream parsing with array path '{arrayPath}'")]
    public static partial IGenericMessage JsonParsingStarted(
        ILogger<T> logger,
        string arrayPath);

    /// <summary>
    /// Logs HTTP streaming pagination.
    /// </summary>
    [MessageLogging(
        EventId = 11009,
        Level = LogLevel.Debug,
        Message = "HTTP stream page {pageNumber}: fetching {pageSize} rows from offset {offset}")]
    public static partial IGenericMessage HttpPageFetch(
        ILogger<T> logger,
        int pageNumber,
        int pageSize,
        long offset);

    /// <summary>
    /// Logs that HTTP streaming is complete.
    /// </summary>
    [MessageLogging(
        EventId = 11010,
        Level = LogLevel.Debug,
        Message = "HTTP streaming complete: {pageCount} pages, {totalRows} total rows")]
    public static partial IGenericMessage HttpStreamComplete(
        ILogger<T> logger,
        int pageCount,
        long totalRows);

    /// <summary>
    /// Logs that what a row format reads or writes does not state one of the format's choices (FDW-3823): no choice is taken in its place.
    /// </summary>
    [MessageLogging(
        EventId = FormatChoiceNotStatedId,
        Level = LogLevel.Error,
        Message = "'{owner}' states no '{choice}' for its {format} rows; a {format} reader or writer takes it from what it reads or writes, and nothing stands in for it", ClientMessage = "'{owner}' states no '{choice}' for its {format} rows; a {format} reader or writer takes it from what it reads or writes, and nothing stands in for it")]
    public static partial IGenericMessage FormatChoiceNotStated(
        ILogger<T> logger,
        string owner,
        string format,
        string choice);

    /// <summary>
    /// Logs that a stated row-format choice cannot be used as it is written (FDW-3823).
    /// </summary>
    [MessageLogging(
        EventId = FormatChoiceNotUsableId,
        Level = LogLevel.Error,
        Message = "'{owner}' states '{value}' as the '{choice}' of its {format} rows, which is not {expected}", ClientMessage = "'{owner}' states a '{choice}' for its {format} rows which is not {expected}")]
    public static partial IGenericMessage FormatChoiceNotUsable(
        ILogger<T> logger,
        string owner,
        string format,
        string choice,
        string value,
        string expected);

    /// <summary>
    /// Logs that a container declares no fields and its row format takes its columns from them (FDW-10451).
    /// </summary>
    [MessageLogging(
        EventId = 61000,
        Level = LogLevel.Error,
        Message = "'{owner}' declares no {required}; its {format} rows take their columns from the declared fields, so declare its fields",
        ClientMessage = "'{owner}' declares no {required}; its {format} rows take their columns from the declared fields, so declare its fields")]
    public static partial IGenericMessage FieldsNotDeclared(
        ILogger<T> logger,
        string owner,
        string format,
        string required);

    /// <summary>
    /// Logs that a fixed-width container has fields without an offset or a width (FDW-10454).
    /// </summary>
    [MessageLogging(
        EventId = 61001,
        Level = LogLevel.Error,
        Message = "'{owner}' declares fields without a StartIndex or a Length: {fields}; its {format} rows hold each field at its offset and width, so declare both for each field",
        ClientMessage = "'{owner}' declares fields without a StartIndex or a Length: {fields}; its {format} rows hold each field at its offset and width, so declare both for each field")]
    public static partial IGenericMessage FieldsWithoutLayout(
        ILogger<T> logger,
        string owner,
        string format,
        string fields);
}
