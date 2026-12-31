using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;
using Fdw.Messages;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Fdw.Services.Connections.PostgreSql.ErrorHandlers;

/// <summary>The errors of PostgreSQL that have a message of their own, found by their SQLSTATE (FDW-10612), or else by its class (FDW-10661).</summary>
/// <remarks>Every other error, a server that cannot be reached included, is a failure of the command and keeps the caller's own message.</remarks>
[TypeCollection(typeof(PostgreSqlErrorHandlerBase), typeof(IPostgreSqlErrorHandler), typeof(PostgreSqlErrorHandlers))]
[ExcludeFromCodeCoverage]
public abstract partial class PostgreSqlErrorHandlers : TypeCollectionBase<PostgreSqlErrorHandlerBase, IPostgreSqlErrorHandler>
{
    private const int ClassLength = 2;

    /// <summary>Gets the coded message for a failed command, and logs it once.</summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="exception">The exception the driver raised.</param>
    /// <param name="commandText">The SQL command text that failed.</param>
    /// <param name="otherwise">Creates the message for an error that has none of its own.</param>
    /// <returns>The message for the failure.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static IGenericMessage FailureMessage(ILogger logger, Exception exception, string commandText, Func<IGenericMessage> otherwise) =>
        exception is PostgresException error && ByError(error.SqlState) is var handler && !ReferenceEquals(handler, NotFound)
            ? handler.CreateFailureMessage(logger, error, commandText)
            : otherwise();

    // The SQLSTATE wins over its class.
    private static IPostgreSqlErrorHandler ByError(string sqlState) =>
        ReferenceEquals(BySqlState(sqlState), NotFound) && sqlState.Length > ClassLength ? BySqlState(sqlState[..ClassLength]) : BySqlState(sqlState);
}
