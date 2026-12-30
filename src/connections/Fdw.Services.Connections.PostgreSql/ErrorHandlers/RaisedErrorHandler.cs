using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Services.Connections.PostgreSql.Logging;
using Microsoft.Extensions.Logging;
using Npgsql;
using Fdw.Results;

namespace Fdw.Services.Connections.PostgreSql.ErrorHandlers;

/// <summary>SQLSTATE class P0: an error a script or function raises.</summary>
[TypeOption(typeof(PostgreSqlErrorHandlers), "RaisedError")]
[ExcludeFromCodeCoverage]
public sealed class RaisedErrorHandler : PostgreSqlErrorHandlerBase
{
    /// <summary>Initializes a new instance of the <see cref="RaisedErrorHandler"/> class.</summary>
    public RaisedErrorHandler()
        : base("RaisedError", "P0")
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes(22007)]
    public override IGenericMessage CreateFailureMessage(ILogger logger, PostgresException exception, string commandText)
        => PostgreSqlConnectionLog<RaisedErrorHandler>.StatementFailed(logger.ForOwner<RaisedErrorHandler>(), exception, commandText, exception.SqlState, exception.MessageText);
}
