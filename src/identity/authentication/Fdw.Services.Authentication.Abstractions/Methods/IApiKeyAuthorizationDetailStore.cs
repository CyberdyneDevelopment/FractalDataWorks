using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Claims.Abstractions;
using Fdw.Results;

namespace Fdw.Services.Authentication.Abstractions.Methods;

/// <summary>
/// The RFC 9396 authorization details an API key was created with (FDW-9649), kept by the key's id whatever its kind. A key given no details
/// has none stored and carries none, as every key made before FDW-9649.
/// </summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IApiKeyAuthorizationDetailStore
{
    /// <summary>Stores the details a key was created with. Called once, as the key is minted; storing none writes nothing.</summary>
    /// <param name="keyId">The key's id: an agent key's <c>KeyId</c> or a personal access token's id.</param>
    /// <param name="details">The key's details, already read and admitted.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or the failure that they could not be stored.</returns>
    Task<Result> Store(Guid keyId, IReadOnlyList<AuthorizationDetail> details, CancellationToken cancellationToken = default);

    /// <summary>Reads the details a key was created with.</summary>
    /// <param name="keyId">The key's id: an agent key's <c>KeyId</c> or a personal access token's id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The key's details, empty for a key that was given none; or the failure that they could not be read.</returns>
    Task<Result<IReadOnlyList<AuthorizationDetail>>> Read(Guid keyId, CancellationToken cancellationToken = default);
}
