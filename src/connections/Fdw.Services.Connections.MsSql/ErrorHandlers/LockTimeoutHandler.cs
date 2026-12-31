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
/// Handles SQL Server error 1222: a lock was not granted within the session's lock timeout (FDW-10131).
/// Another session held the rows, so the same statement can succeed later, as after a deadlock.
/// </summary>
[TypeOption(typeof(SqlErrorHandlers), "LockTimeout")]
[ExcludeFromCodeCoverage]
public sealed class LockTimeoutHandler : SqlErrorHandlerBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="LockTimeoutHandler"/> class.
    /// </summary>
    public LockTimeoutHandler() : base("LockTimeout") { }

    /// <inheritdoc />
    public override IReadOnlyList<int> SqlErrorNumbers => [1222];

    /// <inheritdoc />
    public override bool IsRetryable => true;

    /// <inheritdoc />
    [ReturnsResultCodes(81002)]
    public override IGenericMessage CreateFailureMessage(ILogger logger, Exception ex, string commandText)
        => MsSqlConnectionLogger<LockTimeoutHandler>.SqlLockTimeout(logger.ForOwner<LockTimeoutHandler>(), ex, commandText);
}
