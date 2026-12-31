using Fdw.Collections;
using Fdw.Messages;
using Fdw.Results;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.Sqlite.ErrorHandlers;

/// <summary>The message for one kind of error of SQLite, found by its extended or primary result code.</summary>
public interface ISqliteErrorHandler : ITypeOption<int, SqliteErrorHandlerBase>
{
    /// <summary>Gets the extended result code of the error. A primary code is the extended code of an error with no further detail.</summary>
    int ExtendedErrorCode { get; }

    /// <summary>Creates the coded message for the error and logs it.</summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="exception">The error of the database.</param>
    /// <param name="connectionName">The name of the connection.</param>
    /// <returns>The message for the failure.</returns>
    [ReturnsResultCodeRange(20000, 49999)]
    [ReturnsResultCodeRange(60000, 119999)]
    IGenericMessage CreateFailureMessage(ILogger logger, SqliteException exception, string connectionName);
}
