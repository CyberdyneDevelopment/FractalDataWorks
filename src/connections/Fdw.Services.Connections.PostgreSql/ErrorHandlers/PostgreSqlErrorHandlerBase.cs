using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;
using Fdw.Messages;
using Fdw.Results;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Fdw.Services.Connections.PostgreSql.ErrorHandlers;

/// <summary>Base class for the PostgreSQL error handlers.</summary>
[ExcludeFromCodeCoverage]
public abstract class PostgreSqlErrorHandlerBase : TypeOptionBase<PostgreSqlErrorHandlerBase>, IPostgreSqlErrorHandler
{
    /// <summary>Initializes a new instance of the <see cref="PostgreSqlErrorHandlerBase"/> class.</summary>
    /// <param name="name">The name of the handler.</param>
    /// <param name="sqlState">The SQLSTATE of the error, or its class: the first two characters.</param>
    protected PostgreSqlErrorHandlerBase(string name, string sqlState)
        : base(name)
    {
        SqlState = sqlState;
    }

    /// <inheritdoc />
    [TypeLookup("BySqlState")]
    public string SqlState { get; }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 49999)]
    [ReturnsResultCodeRange(60000, 119999)]
    public abstract IGenericMessage CreateFailureMessage(ILogger logger, PostgresException exception, string commandText);
}
