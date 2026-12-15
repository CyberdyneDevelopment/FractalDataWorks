using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Claims.Abstractions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Methods;
using Fdw.Services.Authentication.Authorization;
using Fdw.Services.Users.Clients.Models;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Users.Endpoints;

/// <summary>
/// What the key routes do with a user's API keys of any kind (FDW-8372): each asks the kind, so a route holds no service of a kind's and
/// no branch on one, and a kind added later is minted and listed with no change here. A key's authorization details (FDW-9649) are kept by its
/// id in <see cref="IApiKeyAuthorizationDetailStore"/>, whatever its kind.
/// </summary>
internal static class ApiKeyIssuance
{
    /// <summary>The names of every kind a key may be, for a refusal of a name that is none of them.</summary>
    /// <returns>The names, in order.</returns>
    public static string KindNames() => string.Join(", ", ApiKeyKinds.All().Select(kind => kind.Name).Order(StringComparer.Ordinal));

    /// <summary>
    /// Reads the authorization details a creator asks to give a key, and admits them when each is covered by a detail the creator's own credential
    /// carries (FDW-9649), by the rule a credential's details are narrowed to its holder's grant (<see cref="AuthorizationDetailsGrant"/>, FDW-9648).
    /// </summary>
    /// <param name="creator">The caller creating the key.</param>
    /// <param name="requested">The requested <c>authorization_details</c>; absent or null asks for none.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>
    /// The details, empty when none is asked for; or the refusal (<c>invalid_authorization_details</c>) of a detail that cannot be read or that no
    /// detail the creator carries covers. A creator whose credential carries none holds none, so may give none.
    /// </returns>
    public static IGenericResult<IReadOnlyList<AuthorizationDetail>> Admit(ClaimsPrincipal creator, JsonElement? requested, ILogger logger)
    {
        if (requested is not { ValueKind: not JsonValueKind.Null and not JsonValueKind.Undefined } stated)
            return GenericResult<IReadOnlyList<AuthorizationDetail>>.Success([]);

        var asked = AuthorizationDetailsJson.Read(stated.GetRawText(), logger);
        if (asked.IsFailure || asked.Value!.Count == 0)
            return asked;

        // Why not Narrow alone: it answers everything granted when nothing is asked for; a key given no details is answered above, with none.
        var held = AuthorizationDetailClaims.Read(creator, logger);
        return held.IsFailure ? held : AuthorizationDetailsGrant.Narrow(held.Value!, asked.Value, logger);
    }

    /// <summary>
    /// Mints a key of a kind with the authorization details it was admitted with, and answers it as the routes do; the raw key is in the answer once.
    /// </summary>
    /// <remarks>
    /// The key row states whether the key has details (<see cref="ApiKeyMint.StatesAuthorizationDetails"/>, set here from the details, never by a
    /// caller), and the details are stored after the key is minted, by its id. A key that states details and has none stored is refused when it is
    /// presented, so a key whose store failed never carries its owner's whole grant, whatever becomes of the revoke. The key is still revoked and
    /// the mint fails, so the caller is told and no unusable key is left listed.
    /// </remarks>
    /// <param name="kind">The key's kind.</param>
    /// <param name="services">The request's services.</param>
    /// <param name="userId">The user the key is for.</param>
    /// <param name="userName">The user's name.</param>
    /// <param name="label">The key's label.</param>
    /// <param name="expiresAt">When the key expires; null when it does not.</param>
    /// <param name="details">The key's authorization details, already admitted; empty for a key given none.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The key minted, or the kind's or the store's failure.</returns>
    public static async Task<IGenericResult<ApiKeyIssued>> Mint(
        IApiKeyKind kind, IServiceProvider services, Guid userId, string userName, string label, DateTime? expiresAt,
        IReadOnlyList<AuthorizationDetail> details, ILogger logger, CancellationToken cancellationToken = default)
    {
        // The store is asked for before anything is minted, so a host without one refuses a key with details and mints nothing.
        var store = details.Count == 0 ? null : Store(services, logger);
        if (store is { IsFailure: true })
            return store.ToNewResult<ApiKeyIssued>();

        var minted = await kind.Mint(
            services,
            new ApiKeyMint { UserId = userId, UserName = userName, Label = label, ExpiresAt = expiresAt, StatesAuthorizationDetails = details.Count > 0 },
            cancellationToken).ConfigureAwait(false);
        if (!minted.IsSuccess || minted.Value is null)
            return minted.ToNewResult<ApiKeyIssued>();

        if (store is not null)
        {
            var stored = await store.Value!.Store(minted.Value.KeyId, details, cancellationToken).ConfigureAwait(false);
            if (stored.IsFailure)
                return await Withdraw(kind, services, userId, minted.Value.KeyId, stored, logger, cancellationToken).ConfigureAwait(false);
        }

        return GenericResult<ApiKeyIssued>.Success(new ApiKeyIssued
        {
            KeyId = minted.Value.KeyId,
            Kind = kind.Name,
            Label = minted.Value.Label,
            RawKey = minted.Value.RawKey,
            Prefix = minted.Value.Prefix,
            ExpiresAt = expiresAt,
            AuthorizationDetails = Json(details),
        });
    }

    /// <summary>Every key a user holds, of every kind, each with its authorization details.</summary>
    /// <param name="services">The request's services.</param>
    /// <param name="userId">The user.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// The keys; a kind that cannot list its keys, or a key whose details cannot be read, fails the read, since a list without them would say the
    /// user holds none, or a key reaches more than it does.
    /// </returns>
    public static async Task<IGenericResult<List<ApiKeyState>>> List(
        IServiceProvider services, Guid userId, ILogger logger, CancellationToken cancellationToken = default)
    {
        var store = Store(services, logger);
        if (store.IsFailure)
            return store.ToNewResult<List<ApiKeyState>>();

        var keys = new List<ApiKeyState>();
        foreach (var kind in ApiKeyKinds.All())
        {
            var held = await kind.List(services, userId, cancellationToken).ConfigureAwait(false);
            if (!held.IsSuccess || held.Value is null)
                return held.ToNewResult<List<ApiKeyState>>();

            foreach (var key in held.Value)
            {
                var details = await store.Value!.Read(key.KeyId, cancellationToken).ConfigureAwait(false);
                if (details.IsFailure)
                    return GenericResult.Caused(details, UserEndpointLog.ApiKeyDetailsNotListed(logger, kind.Name, key.KeyId)).ToNewResult<List<ApiKeyState>>();

                keys.Add(new ApiKeyState
                {
                    KeyId = key.KeyId,
                    Kind = kind.Name,
                    Label = key.Label,
                    Prefix = key.Prefix,
                    CreatedAt = key.CreatedAt,
                    ExpiresAt = key.ExpiresAt,
                    LastUsedAt = key.LastUsedAt,
                    AuthorizationDetails = Json(details.Value!),
                });
            }
        }

        return GenericResult<List<ApiKeyState>>.Success(keys);
    }

    // The store of every key's details, or the failure that the host registers none.
    private static IGenericResult<IApiKeyAuthorizationDetailStore> Store(IServiceProvider services, ILogger logger)
        => services.GetService(typeof(IApiKeyAuthorizationDetailStore)) is IApiKeyAuthorizationDetailStore store
            ? GenericResult<IApiKeyAuthorizationDetailStore>.Success(store)
            : GenericResult<IApiKeyAuthorizationDetailStore>.Failure(UserEndpointLog.ApiKeyAuthorizationDetailStoreMissing(logger));

    // A key whose details could not be stored is revoked; the store's failure is passed on whole, with what became of the key after it.
    private static async Task<IGenericResult<ApiKeyIssued>> Withdraw(
        IApiKeyKind kind, IServiceProvider services, Guid userId, Guid keyId, IGenericResult notStored, ILogger logger, CancellationToken cancellationToken)
    {
        var revoked = await kind.Revoke(services, userId, keyId, cancellationToken).ConfigureAwait(false);
        return (revoked.IsSuccess
                ? GenericResult.Caused(notStored, UserEndpointLog.ApiKeyDetailsNotStoredKeyRevoked(logger, kind.Name, keyId))
                : GenericResult.Caused(notStored, UserEndpointLog.ApiKeyDetailsNotStoredKeyNotRevoked(logger, kind.Name, keyId)))
            .ToNewResult<ApiKeyIssued>();
    }

    // The details as the RFC 9396 JSON array an answer carries: [] for a key that has none.
    private static JsonElement Json(IReadOnlyList<AuthorizationDetail> details)
    {
        using var document = JsonDocument.Parse(AuthorizationDetailsJson.Write(details));
        return document.RootElement.Clone();
    }
}
