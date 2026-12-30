using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Data.Sqlite.Logging;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Fdw.Results;

namespace Fdw.Data.Sqlite.ErrorHandlers;

/// <summary>SQLITE_CONSTRAINT_CHECK: a CHECK constraint does not allow the row.</summary>
[TypeOption(typeof(SqliteErrorHandlers), "CheckViolation", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class CheckViolationHandler : SqliteErrorHandlerBase
{
    /// <summary>Initializes a new instance of the <see cref="CheckViolationHandler"/> class.</summary>
    public CheckViolationHandler()
        : base("CheckViolation", 275)
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes(90001)]
    public override IGenericMessage CreateFailureMessage(ILogger logger, SqliteException exception, string connectionName)
        => SqliteConnectionLog<CheckViolationHandler>.CheckViolation(logger.ForOwner<CheckViolationHandler>(), exception, connectionName, exception.Message);
}
