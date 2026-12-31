using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Services.Connections.PostgreSql.Logging;
using Microsoft.Extensions.Logging;
using Npgsql;
using Fdw.Results;

namespace Fdw.Services.Connections.PostgreSql.ErrorHandlers;

/// <summary>SQLSTATE 23505: the key is in the table already.</summary>
[TypeOption(typeof(PostgreSqlErrorHandlers), "UniqueViolation")]
[ExcludeFromCodeCoverage]
public sealed class UniqueViolationHandler : PostgreSqlErrorHandlerBase
{
    /// <summary>Initializes a new instance of the <see cref="UniqueViolationHandler"/> class.</summary>
    public UniqueViolationHandler()
        : base("UniqueViolation", PostgresErrorCodes.UniqueViolation)
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes(40001)]
    public override IGenericMessage CreateFailureMessage(ILogger logger, PostgresException exception, string commandText)
        => PostgreSqlConnectionLog<UniqueViolationHandler>.UniqueViolation(logger.ForOwner<UniqueViolationHandler>(), exception, commandText);
}
