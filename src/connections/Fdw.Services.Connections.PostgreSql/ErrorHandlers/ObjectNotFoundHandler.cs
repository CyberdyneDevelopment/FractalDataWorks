using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Messages;
using Fdw.Services.Connections.PostgreSql.Logging;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Fdw.Services.Connections.PostgreSql.ErrorHandlers;

/// <summary>SQLSTATE 42P01: the table or view is missing.</summary>
[TypeOption(typeof(PostgreSqlErrorHandlers), "ObjectNotFound")]
[ExcludeFromCodeCoverage]
public sealed class ObjectNotFoundHandler : PostgreSqlErrorHandlerBase
{
    /// <summary>Initializes a new instance of the <see cref="ObjectNotFoundHandler"/> class.</summary>
    public ObjectNotFoundHandler()
        : base("ObjectNotFound", PostgresErrorCodes.UndefinedTable)
    {
    }

    /// <inheritdoc />
    public override IGenericMessage CreateFailureMessage(ILogger logger, PostgresException exception, string commandText)
        => PostgreSqlConnectionLog.ObjectNotFound(logger, exception, commandText, exception.MessageText);
}
