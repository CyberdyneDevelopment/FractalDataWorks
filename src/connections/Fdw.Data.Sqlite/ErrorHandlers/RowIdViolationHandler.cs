using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Data.Sqlite.Logging;
using Fdw.Messages;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.Sqlite.ErrorHandlers;

/// <summary>SQLITE_CONSTRAINT_ROWID: the row id is in use already.</summary>
[TypeOption(typeof(SqliteErrorHandlers), "RowIdViolation", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class RowIdViolationHandler : SqliteErrorHandlerBase
{
    /// <summary>Initializes a new instance of the <see cref="RowIdViolationHandler"/> class.</summary>
    public RowIdViolationHandler()
        : base("RowIdViolation", 2579)
    {
    }

    /// <inheritdoc />
    public override IGenericMessage CreateFailureMessage(ILogger logger, SqliteException exception, string connectionName)
        => SqliteConnectionLog.UniqueViolation(logger, exception, connectionName, exception.Message);
}
