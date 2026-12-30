using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Results;

/// <summary>
/// The platform administrator's list of addresses the host may call has an entry that is not a scheme, host and port (FDW-9221).
/// </summary>
/// <remarks>
/// The list is read whole: an entry that cannot be read refuses every address, so a typo never leaves the list narrower than the
/// administrator meant without a word. The message states the entry's position, never the entry or the list. HTTP 500: the host's own
/// setting is wrong, not the caller's request.
/// </remarks>
[TypeOption(typeof(ServicesResultCodes), "OutboundAddressListMalformed", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class OutboundAddressListMalformedCode : ServicesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="OutboundAddressListMalformedCode"/> class.</summary>
    public OutboundAddressListMalformedCode()
        : base(90190, "OutboundAddressListMalformed",
            ResultSeverities.ByName("Error"),
            "Entry {position} of the server setting '{setting}' is not an address of the form scheme://host:port with an http, https or smtp scheme and a stated port, so no address is allowed until a platform administrator corrects it.",
            isRetryable: false)
    {
    }
}
