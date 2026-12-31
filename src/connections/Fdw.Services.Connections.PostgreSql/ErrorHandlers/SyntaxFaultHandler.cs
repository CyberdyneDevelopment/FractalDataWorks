using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Services.Connections.PostgreSql.Logging;
using Microsoft.Extensions.Logging;
using Npgsql;
using Fdw.Results;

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
    [ReturnsResultCodes(22007)]
    public override IGenericMessage CreateFailureMessage(ILogger logger, PostgresException exception, string commandText)
        => PostgreSqlConnectionLog<SyntaxFaultHandler>.StatementFailed(logger.ForOwner<SyntaxFaultHandler>(), exception, commandText, exception.SqlState, exception.MessageText);
}
