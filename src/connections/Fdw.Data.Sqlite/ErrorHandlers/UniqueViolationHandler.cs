using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Data.Sqlite.Logging;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Fdw.Results;

namespace Fdw.Data.Sqlite.ErrorHandlers;

/// <summary>SQLITE_CONSTRAINT_UNIQUE: a unique constraint or index has the value already.</summary>
[TypeOption(typeof(SqliteErrorHandlers), "UniqueViolation", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class UniqueViolationHandler : SqliteErrorHandlerBase
{
    /// <summary>Initializes a new instance of the <see cref="UniqueViolationHandler"/> class.</summary>
    public UniqueViolationHandler()
        : base("UniqueViolation", 2067)
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes(40001)]
    public override IGenericMessage CreateFailureMessage(ILogger logger, SqliteException exception, string connectionName)
        => SqliteConnectionLog<UniqueViolationHandler>.UniqueViolation(logger.ForOwner<UniqueViolationHandler>(), exception, connectionName, exception.Message);
}
