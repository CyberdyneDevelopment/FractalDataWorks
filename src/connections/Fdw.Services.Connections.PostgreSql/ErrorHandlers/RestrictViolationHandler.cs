using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Services.Connections.PostgreSql.Logging;
using Microsoft.Extensions.Logging;
using Npgsql;
using Fdw.Results;

namespace Fdw.Services.Connections.PostgreSql.ErrorHandlers;

/// <summary>SQLSTATE 23001: a foreign key with RESTRICT, which PostgreSQL 18 reports apart from 23503.</summary>
[TypeOption(typeof(PostgreSqlErrorHandlers), "RestrictViolation")]
[ExcludeFromCodeCoverage]
public sealed class RestrictViolationHandler : PostgreSqlErrorHandlerBase
{
    /// <summary>Initializes a new instance of the <see cref="RestrictViolationHandler"/> class.</summary>
    public RestrictViolationHandler()
        : base("RestrictViolation", PostgresErrorCodes.RestrictViolation)
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes(40002)]
    public override IGenericMessage CreateFailureMessage(ILogger logger, PostgresException exception, string commandText)
        => PostgreSqlConnectionLog<RestrictViolationHandler>.ForeignKeyViolation(logger.ForOwner<RestrictViolationHandler>(), exception, commandText);
}
