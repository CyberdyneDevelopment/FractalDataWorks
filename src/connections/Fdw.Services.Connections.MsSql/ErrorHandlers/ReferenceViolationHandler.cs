using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text.RegularExpressions;
using Fdw.Collections.Attributes;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Services.Connections.MsSql.Logging;
using Microsoft.Extensions.Logging;
using Fdw.Results;

namespace Fdw.Services.Connections.MsSql.ErrorHandlers;

/// <summary>
/// Handles SQL Server error 547: a foreign key or a CHECK constraint refused the statement.
/// </summary>
/// <remarks>
/// Foreign key: a referenced row is missing, or the row is still referenced by another. CHECK: the row itself is not allowed (FDW-10588).
/// </remarks>
[TypeOption(typeof(SqlErrorHandlers), "ReferenceViolation")]
[ExcludeFromCodeCoverage]
public sealed partial class ReferenceViolationHandler : SqlErrorHandlerBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ReferenceViolationHandler"/> class.
    /// </summary>
    public ReferenceViolationHandler() : base("ReferenceViolation") { }

    /// <inheritdoc />
    public override IReadOnlyList<int> SqlErrorNumbers => [547];

    /// <inheritdoc />
    public override bool IsRetryable => false;

    /// <inheritdoc />
    [ReturnsResultCodes(40000, 90004)]
    public override IGenericMessage CreateFailureMessage(ILogger logger, Exception ex, string commandText)
        => string.Equals(ConstraintKind().Match(ex.Message).Value, "CHECK", StringComparison.Ordinal)
            ? MsSqlConnectionLogger<ReferenceViolationHandler>.SqlCheckViolation(logger.ForOwner<ReferenceViolationHandler>(), ex, commandText, ex.Message)
            : MsSqlConnectionLogger<ReferenceViolationHandler>.SqlReferenceViolation(logger.ForOwner<ReferenceViolationHandler>(), ex, commandText);

    // The kind of constraint in the server's text. Why the text: the number and the state are the same for both kinds. The kind is a T-SQL word the server
    // writes the same in every language. Why the first match: the names of the constraint and its table can hold such a word too, and they come after the kind
    // (in Hungarian and Norwegian the constraint's name comes before it).
    [GeneratedRegex(@"\b(CHECK|FOREIGN KEY|REFERENCE)\b", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ConstraintKind();
}
