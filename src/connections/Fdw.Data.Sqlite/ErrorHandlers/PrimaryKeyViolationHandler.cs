using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Data.Sqlite.Logging;
using Fdw.Messages;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.Sqlite.ErrorHandlers;

/// <summary>SQLITE_CONSTRAINT_PRIMARYKEY: the primary key has the value already.</summary>
[TypeOption(typeof(SqliteErrorHandlers), "PrimaryKeyViolation", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class PrimaryKeyViolationHandler : SqliteErrorHandlerBase
{
    /// <summary>Initializes a new instance of the <see cref="PrimaryKeyViolationHandler"/> class.</summary>
    public PrimaryKeyViolationHandler()
        : base("PrimaryKeyViolation", 1555)
    {
    }

    /// <inheritdoc />
    public override IGenericMessage CreateFailureMessage(ILogger logger, SqliteException exception, string connectionName)
        => SqliteConnectionLog.UniqueViolation(logger, exception, connectionName, exception.Message);
}
