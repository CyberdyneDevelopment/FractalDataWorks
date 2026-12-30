using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Services.Connections.PostgreSql.Logging;
using Microsoft.Extensions.Logging;
using Npgsql;
using Fdw.Results;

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
    [ReturnsResultCodes(22007)]
    public override IGenericMessage CreateFailureMessage(ILogger logger, PostgresException exception, string commandText)
        => PostgreSqlConnectionLog<ConstraintFaultHandler>.StatementFailed(logger.ForOwner<ConstraintFaultHandler>(), exception, commandText, exception.SqlState, exception.MessageText);
}
