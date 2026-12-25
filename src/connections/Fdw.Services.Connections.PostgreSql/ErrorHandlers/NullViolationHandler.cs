using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Messages;
using Fdw.Services.Connections.PostgreSql.Logging;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Fdw.Services.Connections.PostgreSql.ErrorHandlers;

/// <summary>SQLSTATE 23502: a required column has no value.</summary>
[TypeOption(typeof(PostgreSqlErrorHandlers), "NullViolation")]
[ExcludeFromCodeCoverage]
public sealed class NullViolationHandler : PostgreSqlErrorHandlerBase
{
    /// <summary>Initializes a new instance of the <see cref="NullViolationHandler"/> class.</summary>
    public NullViolationHandler()
        : base("NullViolation", PostgresErrorCodes.NotNullViolation)
    {
    }

    /// <inheritdoc />
    public override IGenericMessage CreateFailureMessage(ILogger logger, PostgresException exception, string commandText)
        => PostgreSqlConnectionLog.NullViolation(logger, exception, commandText, exception.MessageText);
}
