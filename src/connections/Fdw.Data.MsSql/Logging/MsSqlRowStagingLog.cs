using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.MsSql.Logging;

/// <summary>
/// MessageLogging for the reasons a set-based write's source rows cannot be staged (FDW-6952): one coded message per reason, in the Validation
/// band. The bulk update, bulk delete, upsert and absent-key soft delete answer them whole; before, each reason was the text of the
/// translator's own refusal.
/// EventId range: 21040-21041.
/// </summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("MSSQL")]
public static partial class MsSqlRowStagingLog<T>
{
    /// <summary>Logs a source row with no value for a column the write stages, which is refused instead of sent as a NULL.</summary>
    [MessageLogging(EventId = 21040, Level = LogLevel.Error,
        Message = "Source row {rowNumber} has no column '{column}'; a set-based write stages every row's value for it")]
    public static partial IGenericMessage RowColumnMissing(ILogger<T> logger, int rowNumber, string column);

    /// <summary>Logs a binary value, which a set-based write does not carry.</summary>
    [MessageLogging(EventId = 21041, Level = LogLevel.Error,
        Message = "Column '{column}' is binary, which a set-based write does not carry")]
    public static partial IGenericMessage BinaryColumn(ILogger<T> logger, string column);
}
