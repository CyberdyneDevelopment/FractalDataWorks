using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Connections.Results;

/// <summary>A connection was to take a name a current grant holds (FDW-11041).</summary>
/// <remarks>The number puts the code in the Refused category (12): HTTP 409. The message gives the purpose and never whom the name is granted to.</remarks>
[TypeOption(typeof(ConnectionsResultCodes), "ConnectionNameGranted", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class ConnectionNameGrantedCode : ConnectionsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="ConnectionNameGrantedCode"/> class.</summary>
    public ConnectionNameGrantedCode()
        : base(120005, "ConnectionNameGranted",
            ResultSeverities.ByName("Error"),
            "No connection can take the name '{name}': a grant for {purpose} still holds it; end the grant first, then save the connection",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
