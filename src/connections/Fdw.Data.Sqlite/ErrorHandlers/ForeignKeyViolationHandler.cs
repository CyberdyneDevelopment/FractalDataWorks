using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Data.Sqlite.Logging;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Fdw.Results;

namespace Fdw.Data.Sqlite.ErrorHandlers;

/// <summary>SQLITE_CONSTRAINT_FOREIGNKEY: a foreign key does not allow the row, or its removal.</summary>
[TypeOption(typeof(SqliteErrorHandlers), "ForeignKeyViolation", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class ForeignKeyViolationHandler : SqliteErrorHandlerBase
{
    /// <summary>Initializes a new instance of the <see cref="ForeignKeyViolationHandler"/> class.</summary>
    public ForeignKeyViolationHandler()
        : base("ForeignKeyViolation", 787)
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes(40002)]
    public override IGenericMessage CreateFailureMessage(ILogger logger, SqliteException exception, string connectionName)
        => SqliteConnectionLog<ForeignKeyViolationHandler>.ForeignKeyViolation(logger.ForOwner<ForeignKeyViolationHandler>(), exception, connectionName);
}
