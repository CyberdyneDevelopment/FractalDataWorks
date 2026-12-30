using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Data.Sqlite.Logging;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Fdw.Results;

namespace Fdw.Data.Sqlite.ErrorHandlers;

/// <summary>SQLITE_CONSTRAINT: a constraint with no handler of its own, such as an error a trigger raises.</summary>
[TypeOption(typeof(SqliteErrorHandlers), "ConstraintFault", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class ConstraintFaultHandler : SqliteErrorHandlerBase
{
    /// <summary>Initializes a new instance of the <see cref="ConstraintFaultHandler"/> class.</summary>
    public ConstraintFaultHandler()
        : base("ConstraintFault", 19)
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes(22007)]
    public override IGenericMessage CreateFailureMessage(ILogger logger, SqliteException exception, string connectionName)
        => SqliteConnectionLog<ConstraintFaultHandler>.StatementFailed(logger.ForOwner<ConstraintFaultHandler>(), exception, connectionName, exception.SqliteExtendedErrorCode, exception.Message);
}
