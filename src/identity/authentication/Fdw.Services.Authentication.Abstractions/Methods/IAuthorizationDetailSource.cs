using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Claims.Abstractions;
using Fdw.Results;

namespace Fdw.Services.Authentication.Abstractions.Methods;

/// <summary>
/// A host's own grants of RFC 9396 authorization details to a user (FDW-9715), beyond the tenant detail FDW derives from the user's audience.
/// An API key states details and the handler checks them against the owner's granted set: the tenant detail plus what every registered source
/// answers. A grant that changes (one is revoked) changes what a key may carry the next time it is presented.
/// </summary>
/// <remarks>
/// Registered the way the platform's other plural pieces are, once per implementation, with
/// <c>TryAddEnumerable(ServiceDescriptor.Scoped&lt;IAuthorizationDetailSource, TSource&gt;())</c>; the handler asks every one registered. It runs before
/// the request has a caller, in the system authentication context.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IAuthorizationDetailSource
{
    /// <summary>Reads the details the source grants a user.</summary>
    /// <param name="ownerUserId">The user who owns the key.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The details granted now, empty when the source grants none; or the failure that they could not be read, which refuses the key.</returns>
    Task<Result<IReadOnlyList<AuthorizationDetail>>> Granted(Guid ownerUserId, CancellationToken cancellationToken = default);
}
