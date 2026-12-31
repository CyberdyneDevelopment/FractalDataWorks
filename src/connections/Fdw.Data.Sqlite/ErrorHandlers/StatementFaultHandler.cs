using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Data.Sqlite.Logging;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Fdw.Results;

namespace Fdw.Data.Sqlite.ErrorHandlers;

/// <summary>SQLITE_ERROR: a syntax error, a missing table or column, or another fault of the statement.</summary>
[TypeOption(typeof(SqliteErrorHandlers), "StatementFault", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class StatementFaultHandler : SqliteErrorHandlerBase
{
    /// <summary>Initializes a new instance of the <see cref="StatementFaultHandler"/> class.</summary>
    public StatementFaultHandler()
        : base("StatementFault", 1)
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes(22007)]
    public override IGenericMessage CreateFailureMessage(ILogger logger, SqliteException exception, string connectionName)
        => SqliteConnectionLog<StatementFaultHandler>.StatementFailed(logger.ForOwner<StatementFaultHandler>(), exception, connectionName, exception.SqliteExtendedErrorCode, exception.Message);
}
