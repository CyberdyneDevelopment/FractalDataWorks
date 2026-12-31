using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Outbound;

/// <summary>
/// Decides whether the host may call an address a caller stated (FDW-9221).
/// </summary>
/// <remarks>
/// An Http connection's base address, a webhook address and a token address are stated by whoever may write them, and the host calls them
/// with the host's own network position. The platform administrator owns the list of addresses the host may call; nothing in code lists
/// any, and an address is allowed only when the list states its scheme, host and port. A list that is not stated allows none.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IOutboundAddressPolicy
{
    /// <summary>Checks an address against the platform administrator's list of allowed addresses.</summary>
    /// <param name="address">The address the host would call; its scheme, host and port are what is compared.</param>
    /// <param name="cancellationToken">Ends the read of the list.</param>
    /// <returns>
    /// Success when the list states the address's scheme, host and port; <c>OutboundAddressNotAllowed</c> when it does not or lists none; or the
    /// failure of the read of the list, which is never read as "allowed".
    /// </returns>
    Task<Result> Check(Uri address, CancellationToken cancellationToken = default);

    /// <summary>Checks that a request names the address of the connection that sends it (FDW-9244).</summary>
    /// <param name="connectionAddress">The connection's own address; its scheme, host and port are what is compared.</param>
    /// <param name="requested">The address the request is sent to, after the connection's base address and the request's path are combined.</param>
    /// <returns>Success when the request's scheme, host and port are the connection's own; <c>RequestLeavesConnectionAddress</c> otherwise.</returns>
    /// <remarks>An absolute path, a source address or a next link that names another host would otherwise send the connection's headers there, so a connection's request is judged on this as well as on <see cref="Check"/>.</remarks>
    Result CheckBound(Uri connectionAddress, Uri requested);
}
