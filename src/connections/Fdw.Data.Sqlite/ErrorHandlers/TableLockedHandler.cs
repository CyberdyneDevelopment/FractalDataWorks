using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Data.Sqlite.Logging;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Fdw.Results;

namespace Fdw.Data.Sqlite.ErrorHandlers;

/// <summary>SQLITE_LOCKED: a statement on the same connection or shared cache has a lock on the table.</summary>
[TypeOption(typeof(SqliteErrorHandlers), "TableLocked", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class TableLockedHandler : SqliteErrorHandlerBase
{
    /// <summary>Initializes a new instance of the <see cref="TableLockedHandler"/> class.</summary>
    public TableLockedHandler()
        : base("TableLocked", 6)
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes(81001)]
    public override IGenericMessage CreateFailureMessage(ILogger logger, SqliteException exception, string connectionName)
        => SqliteConnectionLog<TableLockedHandler>.DatabaseLocked(logger.ForOwner<TableLockedHandler>(), exception, connectionName, exception.Message);
}
