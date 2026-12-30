using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Connections.Results;

/// <summary>A connection that serves a purpose was given another name (FDW-10801).</summary>
/// <remarks>The number puts the code in the Refused category (12): HTTP 409.</remarks>
[TypeOption(typeof(ConnectionsResultCodes), "ConnectionKeepsItsName", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class ConnectionKeepsItsNameCode : ConnectionsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="ConnectionKeepsItsNameCode"/> class.</summary>
    public ConnectionKeepsItsNameCode()
        : base(120003, "ConnectionKeepsItsName",
            ResultSeverities.ByName("Error"),
            "Connection '{name}' serves the purpose {purpose} and cannot be renamed to '{newName}'; revoke or move its grant, or take it off the ConnectionPurposes of the hosts, first",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
