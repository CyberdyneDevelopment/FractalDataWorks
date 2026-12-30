using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Connections.Results;

/// <summary>A connection granted for a purpose was asked for, or stated in a data store, for general use (FDW-10801).</summary>
/// <remarks>The number puts the code in the Refused category (12): HTTP 409, and no failure counted against the pipeline that ran.</remarks>
[TypeOption(typeof(ConnectionsResultCodes), "ConnectionServesPurpose", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class ConnectionServesPurposeCode : ConnectionsResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="ConnectionServesPurposeCode"/> class.</summary>
    public ConnectionServesPurposeCode()
        : base(120002, "ConnectionServesPurpose",
            ResultSeverities.ByName("Error"),
            "Connection '{name}' serves the purpose {purpose} and cannot be used as a data store's connection",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
