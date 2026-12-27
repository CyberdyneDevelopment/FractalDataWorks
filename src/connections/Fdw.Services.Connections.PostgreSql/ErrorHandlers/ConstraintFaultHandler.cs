using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Messages;
using Fdw.Services.Connections.PostgreSql.Logging;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Fdw.Services.Connections.PostgreSql.ErrorHandlers;

/// <summary>SQLSTATE class 23: a constraint with no handler of its own.</summary>
[TypeOption(typeof(PostgreSqlErrorHandlers), "ConstraintFault")]
[ExcludeFromCodeCoverage]
public sealed class ConstraintFaultHandler : PostgreSqlErrorHandlerBase
{
    /// <summary>Initializes a new instance of the <see cref="ConstraintFaultHandler"/> class.</summary>
    public ConstraintFaultHandler()
        : base("ConstraintFault", "23")
    {
    }

    /// <inheritdoc />
    public override IGenericMessage CreateFailureMessage(ILogger logger, PostgresException exception, string commandText)
        => PostgreSqlConnectionLog.StatementFailed(logger, exception, commandText, exception.SqlState, exception.MessageText);
}
