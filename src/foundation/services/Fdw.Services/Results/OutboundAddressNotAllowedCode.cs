using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Results;

/// <summary>
/// An address a caller stated is not one the platform administrator allows the host to call (FDW-9221).
/// </summary>
/// <remarks>
/// Raised where the host would connect to an address a caller stated (an Http connection's base address, a webhook address, a token address)
/// and the platform administrator's list of allowed addresses does not list it, or lists none. The message states the address and never the
/// list. A validation code, because only those carry their reason to the caller (FDW-1046). HTTP 400.
/// </remarks>
[TypeOption(typeof(ServicesResultCodes), "OutboundAddressNotAllowed", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class OutboundAddressNotAllowedCode : ServicesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="OutboundAddressNotAllowedCode"/> class.</summary>
    public OutboundAddressNotAllowedCode()
        : base(20190, "OutboundAddressNotAllowed",
            ResultSeverities.ByName("Error"),
            "The address '{address}' is not one the platform administrator allows this host to call. A platform administrator lists the addresses the host may call (scheme, host and port each) in the server setting '{setting}'; while it lists none, no address is allowed.",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
