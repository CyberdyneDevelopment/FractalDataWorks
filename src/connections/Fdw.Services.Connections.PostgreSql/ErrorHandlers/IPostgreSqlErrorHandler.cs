using Fdw.Collections;
using Fdw.Messages;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Fdw.Services.Connections.PostgreSql.ErrorHandlers;

/// <summary>The message for one kind of error of PostgreSQL, found by its SQLSTATE or the class of it.</summary>
public interface IPostgreSqlErrorHandler : ITypeOption<int, PostgreSqlErrorHandlerBase>
{
    /// <summary>Gets the SQLSTATE of the error, or its class: the first two characters.</summary>
    string SqlState { get; }

    /// <summary>Creates the coded message for the error and logs it.</summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="exception">The error of the server.</param>
    /// <param name="commandText">The SQL command text that failed.</param>
    /// <returns>The message for the failure.</returns>
    [ReturnsResultCodeRange(20000, 49999)]
    [ReturnsResultCodeRange(60000, 119999)]
    IGenericMessage CreateFailureMessage(ILogger logger, PostgresException exception, string commandText);
}
