using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Data.Sqlite.Logging;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Fdw.Results;

namespace Fdw.Data.Sqlite.ErrorHandlers;

/// <summary>SQLITE_BUSY: another connection has a lock on the database.</summary>
[TypeOption(typeof(SqliteErrorHandlers), "DatabaseBusy", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class DatabaseBusyHandler : SqliteErrorHandlerBase
{
    /// <summary>Initializes a new instance of the <see cref="DatabaseBusyHandler"/> class.</summary>
    public DatabaseBusyHandler()
        : base("DatabaseBusy", 5)
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes(81001)]
    public override IGenericMessage CreateFailureMessage(ILogger logger, SqliteException exception, string connectionName)
        => SqliteConnectionLog<DatabaseBusyHandler>.DatabaseLocked(logger.ForOwner<DatabaseBusyHandler>(), exception, connectionName, exception.Message);
}
