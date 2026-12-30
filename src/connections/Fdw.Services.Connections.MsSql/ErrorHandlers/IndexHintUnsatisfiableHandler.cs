using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Services.Connections.MsSql.Logging;
using Microsoft.Extensions.Logging;
using Fdw.Results;

namespace Fdw.Services.Connections.MsSql.ErrorHandlers;

/// <summary>
/// Handles SQL Server error 8622: the statement states an index hint (<c>FORCESEEK</c>) that no index of the table can satisfy, so SQL Server could not
/// produce a plan. A configuration write states <c>FORCESEEK</c> on its close or delete (soft-delete mode <c>KeyMatches</c>, FDW-9487), on its update in place
/// (<c>UpdateCommand.SeeksRows</c>, FDW-10448) and on its claim, and leaves only the key open to the seek (FDW-10108), so this means the database lacks an index on that key with no filter on a true/false column: a
/// deployment fault, not bad input.
/// </summary>
/// <remarks>
/// Without this handler the error was claimed by class (<see cref="StatementFailedHandler"/>) and answered 400 "check your input", which the caller cannot
/// fix. The databases check <c>scripts/read-key-index-check.py</c> (write keys) keeps every configuration write key indexed; this answers the database
/// that was built without one. Retrying the same statement fails the same way.
/// </remarks>
[TypeOption(typeof(SqlErrorHandlers), "IndexHintUnsatisfiable")]
[ExcludeFromCodeCoverage]
public sealed class IndexHintUnsatisfiableHandler : SqlErrorHandlerBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="IndexHintUnsatisfiableHandler"/> class.
    /// </summary>
    public IndexHintUnsatisfiableHandler() : base("IndexHintUnsatisfiable") { }

    /// <inheritdoc />
    public override IReadOnlyList<int> SqlErrorNumbers => [8622];

    /// <inheritdoc />
    public override bool IsRetryable => false;

    /// <inheritdoc />
    [ReturnsResultCodes(61007)]
    public override IGenericMessage CreateFailureMessage(ILogger logger, Exception ex, string commandText)
        => MsSqlConnectionLogger<IndexHintUnsatisfiableHandler>.SqlIndexHintUnsatisfiable(logger.ForOwner<IndexHintUnsatisfiableHandler>(), ex, commandText);
}
