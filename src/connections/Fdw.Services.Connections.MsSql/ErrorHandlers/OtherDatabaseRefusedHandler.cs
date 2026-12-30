using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Connections.MsSql.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.MsSql.ErrorHandlers;

/// <summary>
/// Handles the errors SQL Server gives a statement that reaches outside its session's own database (FDW-10829): 916 (another database), 15274 (a linked
/// server) and 15562 (a module that acts as another user).
/// </summary>
[TypeOption(typeof(SqlErrorHandlers), "OtherDatabaseRefused")]
[ExcludeFromCodeCoverage]
public sealed class OtherDatabaseRefusedHandler : SqlErrorHandlerBase
{
    /// <summary>Initializes a new instance of the <see cref="OtherDatabaseRefusedHandler"/> class.</summary>
    public OtherDatabaseRefusedHandler() : base("OtherDatabaseRefused") { }

    /// <inheritdoc />
    public override IReadOnlyList<int> SqlErrorNumbers => [916, 15274, 15562];

    /// <inheritdoc />
    public override bool IsRetryable => false;

    /// <inheritdoc />
    [ReturnsResultCodes(100829)]
    public override IGenericMessage CreateFailureMessage(ILogger logger, Exception ex, string commandText)
        => MsSqlConnectionLogger<OtherDatabaseRefusedHandler>.OtherDatabaseRefused(logger.ForOwner<OtherDatabaseRefusedHandler>(), ex, commandText);
}
