using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Data.Sqlite.Logging;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Fdw.Results;

namespace Fdw.Data.Sqlite.ErrorHandlers;

/// <summary>SQLITE_TOOBIG: a value is over the size limit.</summary>
[TypeOption(typeof(SqliteErrorHandlers), "ValueTooLarge", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class ValueTooLargeHandler : SqliteErrorHandlerBase
{
    /// <summary>Initializes a new instance of the <see cref="ValueTooLargeHandler"/> class.</summary>
    public ValueTooLargeHandler()
        : base("ValueTooLarge", 18)
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes(22007)]
    public override IGenericMessage CreateFailureMessage(ILogger logger, SqliteException exception, string connectionName)
        => SqliteConnectionLog<ValueTooLargeHandler>.StatementFailed(logger.ForOwner<ValueTooLargeHandler>(), exception, connectionName, exception.SqliteExtendedErrorCode, exception.Message);
}
