using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Services.Connections.PostgreSql.Logging;
using Microsoft.Extensions.Logging;
using Npgsql;
using Fdw.Results;

namespace Fdw.Services.Connections.PostgreSql.ErrorHandlers;

/// <summary>SQLSTATE 42501: the login may not do this.</summary>
[TypeOption(typeof(PostgreSqlErrorHandlers), "PermissionDenied")]
[ExcludeFromCodeCoverage]
public sealed class PermissionDeniedHandler : PostgreSqlErrorHandlerBase
{
    /// <summary>Initializes a new instance of the <see cref="PermissionDeniedHandler"/> class.</summary>
    public PermissionDeniedHandler()
        : base("PermissionDenied", PostgresErrorCodes.InsufficientPrivilege)
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes(69002)]
    public override IGenericMessage CreateFailureMessage(ILogger logger, PostgresException exception, string commandText)
        => PostgreSqlConnectionLog<PermissionDeniedHandler>.PermissionDenied(logger.ForOwner<PermissionDeniedHandler>(), exception, commandText, exception.MessageText);
}
