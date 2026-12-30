using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Data.Sqlite.Logging;
using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Fdw.Results;

namespace Fdw.Data.Sqlite.ErrorHandlers;

/// <summary>SQLITE_MISMATCH: a value is of the wrong type.</summary>
[TypeOption(typeof(SqliteErrorHandlers), "TypeMismatch", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class TypeMismatchHandler : SqliteErrorHandlerBase
{
    /// <summary>Initializes a new instance of the <see cref="TypeMismatchHandler"/> class.</summary>
    public TypeMismatchHandler()
        : base("TypeMismatch", 20)
    {
    }

    /// <inheritdoc />
    [ReturnsResultCodes(22007)]
    public override IGenericMessage CreateFailureMessage(ILogger logger, SqliteException exception, string connectionName)
        => SqliteConnectionLog<TypeMismatchHandler>.StatementFailed(logger.ForOwner<TypeMismatchHandler>(), exception, connectionName, exception.SqliteExtendedErrorCode, exception.Message);
}
