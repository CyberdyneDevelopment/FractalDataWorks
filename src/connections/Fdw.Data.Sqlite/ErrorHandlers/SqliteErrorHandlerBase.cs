using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;
using Fdw.Messages;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace Fdw.Data.Sqlite.ErrorHandlers;

/// <summary>Base class for the SQLite error handlers.</summary>
[ExcludeFromCodeCoverage]
public abstract class SqliteErrorHandlerBase : TypeOptionBase<SqliteErrorHandlerBase>, ISqliteErrorHandler
{
    /// <summary>Initializes a new instance of the <see cref="SqliteErrorHandlerBase"/> class.</summary>
    /// <param name="name">The name of the handler.</param>
    /// <param name="extendedErrorCode">The extended result code of the error, or its primary code.</param>
    protected SqliteErrorHandlerBase(string name, int extendedErrorCode)
        : base(name)
    {
        ExtendedErrorCode = extendedErrorCode;
    }

    /// <inheritdoc />
    [TypeLookup("ByExtendedErrorCode")]
    public int ExtendedErrorCode { get; }

    /// <inheritdoc />
    public abstract IGenericMessage CreateFailureMessage(ILogger logger, SqliteException exception, string connectionName);
}
