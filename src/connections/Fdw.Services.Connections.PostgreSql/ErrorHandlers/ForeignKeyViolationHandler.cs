using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Messages;
using Fdw.Services.Connections.PostgreSql.Logging;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Fdw.Services.Connections.PostgreSql.ErrorHandlers;

/// <summary>SQLSTATE 23503: a referenced row is missing, or the row is still referenced by another.</summary>
[TypeOption(typeof(PostgreSqlErrorHandlers), "ForeignKeyViolation")]
[ExcludeFromCodeCoverage]
public sealed class ForeignKeyViolationHandler : PostgreSqlErrorHandlerBase
{
    /// <summary>Initializes a new instance of the <see cref="ForeignKeyViolationHandler"/> class.</summary>
    public ForeignKeyViolationHandler()
        : base("ForeignKeyViolation", PostgresErrorCodes.ForeignKeyViolation)
    {
    }

    /// <inheritdoc />
    public override IGenericMessage CreateFailureMessage(ILogger logger, PostgresException exception, string commandText)
        => PostgreSqlConnectionLog.ForeignKeyViolation(logger, exception, commandText);
}
