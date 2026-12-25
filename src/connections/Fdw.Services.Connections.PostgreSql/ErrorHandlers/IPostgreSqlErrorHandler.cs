using Fdw.Collections;
using Fdw.Messages;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Fdw.Services.Connections.PostgreSql.ErrorHandlers;

/// <summary>The message for one kind of row that PostgreSQL refuses, found by its SQLSTATE.</summary>
public interface IPostgreSqlErrorHandler : ITypeOption<int, PostgreSqlErrorHandlerBase>
{
    /// <summary>Gets the SQLSTATE of the error.</summary>
    string SqlState { get; }

    /// <summary>Creates the coded message for the error and logs it.</summary>
    /// <param name="logger">The logger instance.</param>
    /// <param name="exception">The error of the server.</param>
    /// <param name="commandText">The SQL command text that failed.</param>
    /// <returns>The message for the failure.</returns>
    IGenericMessage CreateFailureMessage(ILogger logger, PostgresException exception, string commandText);
}
