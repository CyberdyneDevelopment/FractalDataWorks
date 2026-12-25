using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Messages;
using Fdw.Services.Connections.PostgreSql.Logging;
using Microsoft.Extensions.Logging;
using Npgsql;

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
    public override IGenericMessage CreateFailureMessage(ILogger logger, PostgresException exception, string commandText)
        => PostgreSqlConnectionLog.CheckViolation(logger, exception, commandText, exception.MessageText);
}
