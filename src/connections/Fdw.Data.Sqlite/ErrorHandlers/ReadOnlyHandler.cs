using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Data.Sqlite.Logging;
using Fdw.Messages;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.Sqlite.ErrorHandlers;

/// <summary>SQLITE_READONLY: the database is read-only for this connection.</summary>
[TypeOption(typeof(SqliteErrorHandlers), "ReadOnly", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class ReadOnlyHandler : SqliteErrorHandlerBase
{
    /// <summary>Initializes a new instance of the <see cref="ReadOnlyHandler"/> class.</summary>
    public ReadOnlyHandler()
        : base("ReadOnly", 8)
    {
    }

    /// <inheritdoc />
    public override IGenericMessage CreateFailureMessage(ILogger logger, SqliteException exception, string connectionName)
        => SqliteConnectionLog.DatabaseReadOnly(logger, exception, connectionName, exception.Message);
}
