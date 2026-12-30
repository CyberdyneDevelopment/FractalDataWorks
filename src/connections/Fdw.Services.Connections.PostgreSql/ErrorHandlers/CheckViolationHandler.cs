using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Services.Connections.PostgreSql.Logging;
using Microsoft.Extensions.Logging;
using Npgsql;
using Fdw.Results;

namespace Fdw.Services.Connections.PostgreSql.ErrorHandlers;

/// <summary>SQLSTATE 23514: a CHECK constraint does not allow the row.</summary>
[TypeOption(typeof(PostgreSqlErrorHandlers), "CheckViolation")]
[ExcludeFromCodeCoverage]
public sealed class CheckViolationHandler : PostgreSqlErrorHandlerBase
{
    /// <summary>Initializes a new instance of the <see cref="CheckViolationHandler"/> class.</summary>
    public CheckViolationHandler()
        : base("CheckViolation", PostgresErrorCodes.CheckViolation)
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes(90001)]
    public override IGenericMessage CreateFailureMessage(ILogger logger, PostgresException exception, string commandText)
        => PostgreSqlConnectionLog<CheckViolationHandler>.CheckViolation(logger.ForOwner<CheckViolationHandler>(), exception, commandText, exception.MessageText);
}
