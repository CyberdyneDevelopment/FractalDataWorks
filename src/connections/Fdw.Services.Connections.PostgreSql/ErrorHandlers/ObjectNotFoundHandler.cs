using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Services.Connections.PostgreSql.Logging;
using Microsoft.Extensions.Logging;
using Npgsql;
using Fdw.Results;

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
    [ReturnsResultCodes(30000)]
    public override IGenericMessage CreateFailureMessage(ILogger logger, PostgresException exception, string commandText)
        => PostgreSqlConnectionLog<ObjectNotFoundHandler>.ObjectNotFound(logger.ForOwner<ObjectNotFoundHandler>(), exception, commandText, exception.MessageText);
}
