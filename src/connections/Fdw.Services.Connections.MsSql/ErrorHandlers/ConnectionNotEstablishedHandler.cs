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
/// Handles the errors the driver raises itself before SQL Server answers (FDW-8826): error number 0, such as "The target principal name is incorrect. Cannot generate
/// SSPI context", a certificate the driver does not trust, or a pre-login handshake that failed. The sign-in or the connection could not be made.
/// </summary>
/// <remarks>
/// Why a handler of its own and not the severity class: the driver gives such an error class 11, and the class says "the user can correct it" only for an error the server
/// raised, so it was read as a statement the server refused (<c>MSSQL-22007</c>, a 400 telling the caller to check its input). Nothing was refused: the host's own sign-in failed,
/// so the failure is in the Dependency band, a server fault. Like the other driver-side connection failures (-1, 2, 53) it is retryable.
/// </remarks>
[TypeOption(typeof(SqlErrorHandlers), "ConnectionNotEstablished")]
[ExcludeFromCodeCoverage]
public sealed class ConnectionNotEstablishedHandler : SqlErrorHandlerBase
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ConnectionNotEstablishedHandler"/> class.
    /// </summary>
    public ConnectionNotEstablishedHandler() : base("ConnectionNotEstablished") { }

    /// <inheritdoc />
    public override IReadOnlyList<int> SqlErrorNumbers => [0];

    /// <inheritdoc />
    public override bool IsRetryable => true;

    /// <inheritdoc />
    [ReturnsResultCodes(71052)]
    public override IGenericMessage CreateFailureMessage(ILogger logger, Exception ex, string commandText)
        => MsSqlConnectionLogger<ConnectionNotEstablishedHandler>.SqlConnectionNotEstablished(logger.ForOwner<ConnectionNotEstablishedHandler>(), ex, commandText);
}
