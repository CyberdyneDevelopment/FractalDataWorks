using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;
using Fdw.Data.Sqlite.Logging;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Results;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.Sqlite.ErrorHandlers;

/// <summary>The errors of SQLite that have a message of their own, found by their extended result code (FDW-10657), or else by their primary code (FDW-10661).</summary>
/// <remarks>Every other error is a failed execution, <see cref="SqliteConnectionLog{T}.ExecutionFailedWithException"/>.</remarks>
[TypeCollection(typeof(SqliteErrorHandlerBase), typeof(ISqliteErrorHandler), typeof(SqliteErrorHandlers))]
[ExcludeFromCodeCoverage]
public abstract partial class SqliteErrorHandlers : TypeCollectionBase<SqliteErrorHandlerBase, ISqliteErrorHandler>
{
    /// <summary>Gets the coded message for a failed command or commit, and logs it once.</summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="exception">The exception the driver raised.</param>
    /// <param name="connectionName">The name of the connection.</param>
    /// <returns>The message for the failure.</returns>
    [ReturnsResultCodeRange(20000, 49999)]
    [ReturnsResultCodeRange(60000, 119999)]
    public static IGenericMessage FailureMessage(ILogger logger, Exception exception, string connectionName) =>
        exception is SqliteException error && ByError(error) is var handler && !ReferenceEquals(handler, NotFound)
            ? handler.CreateFailureMessage(logger, error, connectionName)
            : SqliteConnectionLog<SqliteErrorHandlers>.ExecutionFailedWithException(logger.ForOwner<SqliteErrorHandlers>(), exception, connectionName);

    // The extended code wins over the primary code.
    private static ISqliteErrorHandler ByError(SqliteException error) =>
        ReferenceEquals(ByExtendedErrorCode(error.SqliteExtendedErrorCode), NotFound)
            ? ByExtendedErrorCode(error.SqliteErrorCode)
            : ByExtendedErrorCode(error.SqliteExtendedErrorCode);
}
