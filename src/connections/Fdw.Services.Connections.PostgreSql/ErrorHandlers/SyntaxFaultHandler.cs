using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Messages;
using Fdw.Services.Connections.PostgreSql.Logging;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Fdw.Services.Connections.PostgreSql.ErrorHandlers;

/// <summary>SQLSTATE class 42: a syntax error, or an object the statement cannot use.</summary>
[TypeOption(typeof(PostgreSqlErrorHandlers), "SyntaxFault")]
[ExcludeFromCodeCoverage]
public sealed class SyntaxFaultHandler : PostgreSqlErrorHandlerBase
{
    /// <summary>Initializes a new instance of the <see cref="SyntaxFaultHandler"/> class.</summary>
    public SyntaxFaultHandler()
        : base("SyntaxFault", "42")
    {
    }

    /// <inheritdoc />
    public override IGenericMessage CreateFailureMessage(ILogger logger, PostgresException exception, string commandText)
        => PostgreSqlConnectionLog.StatementFailed(logger, exception, commandText, exception.SqlState, exception.MessageText);
}
