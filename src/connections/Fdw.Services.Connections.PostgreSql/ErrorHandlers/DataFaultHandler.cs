using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Services.Connections.PostgreSql.Logging;
using Microsoft.Extensions.Logging;
using Npgsql;
using Fdw.Results;

namespace Fdw.Services.Connections.PostgreSql.ErrorHandlers;

/// <summary>SQLSTATE class 22: a value the statement cannot use, such as a divide by zero.</summary>
[TypeOption(typeof(PostgreSqlErrorHandlers), "DataFault")]
[ExcludeFromCodeCoverage]
public sealed class DataFaultHandler : PostgreSqlErrorHandlerBase
{
    /// <summary>Initializes a new instance of the <see cref="DataFaultHandler"/> class.</summary>
    public DataFaultHandler()
        : base("DataFault", "22")
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes(22007)]
    public override IGenericMessage CreateFailureMessage(ILogger logger, PostgresException exception, string commandText)
        => PostgreSqlConnectionLog<DataFaultHandler>.StatementFailed(logger.ForOwner<DataFaultHandler>(), exception, commandText, exception.SqlState, exception.MessageText);
}
