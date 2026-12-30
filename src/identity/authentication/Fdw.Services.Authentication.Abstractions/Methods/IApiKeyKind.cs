using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Results;

namespace Fdw.Services.Authentication.Abstractions.Methods;

/// <summary>
/// A kind of API key a user may hold (FDW-8372): a personal access token, an agent key, or another a package adds as an option of
/// <see cref="ApiKeyKinds"/>. The kind owns everything that differs between kinds, so the API key handler, the key routes and the
/// validator find it by its name or by its format and never branch on which kind it is.
/// </summary>
/// <remarks>
/// A kind's service is the request's: the credential services are scoped, so each member is handed the request's services and resolves
/// its own service from them for the call. Nothing keeps them.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IApiKeyKind : ITypeOption<int>
{
    /// <summary>Gets how a key of this kind is called in the log and the sign-in record: "agent key", "personal access token".</summary>
    string Credential { get; }

    /// <summary>Whether a raw key is in this kind's format; a failure when the kind's service cannot say.</summary>
    /// <param name="services">The request's services.</param>
    /// <param name="rawKey">The key as presented.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>True when the key is this kind's.</returns>
    Task<Result<bool>> Recognises(IServiceProvider services, string rawKey, CancellationToken cancellationToken = default);

    /// <summary>Validates a key of this kind: its owner, whether it is valid, and the claims a key of this kind adds.</summary>
    /// <param name="services">The request's services.</param>
    /// <param name="rawKey">The key as presented.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The validation; a failure when the kind's service failed.</returns>
    Task<Result<ApiKeyValidation>> Validate(IServiceProvider services, string rawKey, CancellationToken cancellationToken = default);

    /// <summary>The permission a key of this kind must hold on this host, as the API key service's configuration states it; none when it states none.</summary>
    /// <param name="configuration">The API key authentication service's configuration.</param>
    /// <returns>The permission, or null when the configuration requires none for this kind.</returns>
    string? RequiredPermission(IApiKeyAuthenticationConfiguration configuration);

    /// <summary>Mints a key of this kind for a user; the raw key is in the answer once.</summary>
    /// <param name="services">The request's services.</param>
    /// <param name="mint">The user and the key's label and expiry.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The key minted.</returns>
    Task<Result<ApiKeyMinted>> Mint(IServiceProvider services, ApiKeyMint mint, CancellationToken cancellationToken = default);

    /// <summary>The keys of this kind a user holds.</summary>
    /// <param name="services">The request's services.</param>
    /// <param name="userId">The user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Each key; a failure when the kind's service failed.</returns>
    Task<Result<IReadOnlyList<ApiKeyHeld>>> List(IServiceProvider services, Guid userId, CancellationToken cancellationToken = default);

    /// <summary>Revokes one of a user's keys of this kind.</summary>
    /// <param name="services">The request's services.</param>
    /// <param name="userId">The user.</param>
    /// <param name="keyId">The key.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or the kind's service's failure.</returns>
    Task<Result> Revoke(IServiceProvider services, Guid userId, Guid keyId, CancellationToken cancellationToken = default);
}
