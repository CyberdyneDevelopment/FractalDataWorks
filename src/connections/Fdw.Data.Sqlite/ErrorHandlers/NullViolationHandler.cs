using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Data.Sqlite.Logging;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Fdw.Results;

namespace Fdw.Data.Sqlite.ErrorHandlers;

/// <summary>SQLITE_CONSTRAINT_NOTNULL: a required column has no value.</summary>
[TypeOption(typeof(SqliteErrorHandlers), "NullViolation", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class NullViolationHandler : SqliteErrorHandlerBase
{
    /// <summary>Initializes a new instance of the <see cref="NullViolationHandler"/> class.</summary>
    public NullViolationHandler()
        : base("NullViolation", 1299)
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes(90000)]
    public override IGenericMessage CreateFailureMessage(ILogger logger, SqliteException exception, string connectionName)
        => SqliteConnectionLog<NullViolationHandler>.NullViolation(logger.ForOwner<NullViolationHandler>(), exception, connectionName, exception.Message);
}
