using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Results;

/// <summary>
/// A request on a connection names an address other than the connection's own (FDW-9244).
/// </summary>
/// <remarks>
/// Raised where a client bound to its connection's address is asked to send a request whose scheme, host or port differ (an absolute path or
/// source address, or a next link an answer carried): the connection's headers go only to its own address. The message states both addresses and
/// never a header or the list. A validation code, because only those carry their reason to the caller (FDW-1046). HTTP 400.
/// </remarks>
[TypeOption(typeof(ServicesResultCodes), "RequestLeavesConnectionAddress", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class RequestLeavesConnectionAddressCode : ServicesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="RequestLeavesConnectionAddressCode"/> class.</summary>
    public RequestLeavesConnectionAddressCode()
        : base(20191, "RequestLeavesConnectionAddress",
            ResultSeverities.ByName("Error"),
            "The request names '{requested}', which is not the address of this connection ('{connection}'). A connection's requests, and the headers it carries, go only to its own address.",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
