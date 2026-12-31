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
/// Handles SQL Server error 229: permission denied.
/// The database user lacks required schema or table permissions.
/// </summary>
[TypeOption(typeof(SqlErrorHandlers), "PermissionDenied")]
[ExcludeFromCodeCoverage]
public sealed class PermissionDeniedHandler : SqlErrorHandlerBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PermissionDeniedHandler"/> class.
    /// </summary>
    public PermissionDeniedHandler() : base("PermissionDenied") { }

    /// <inheritdoc />
    public override IReadOnlyList<int> SqlErrorNumbers => [229];

    /// <inheritdoc />
    public override bool IsRetryable => false;

    /// <inheritdoc />
    [ReturnsResultCodes(69001)]
    public override IGenericMessage CreateFailureMessage(ILogger logger, Exception ex, string commandText)
        => MsSqlConnectionLogger<PermissionDeniedHandler>.PermissionDenied(logger.ForOwner<PermissionDeniedHandler>(), ex, commandText);
}
