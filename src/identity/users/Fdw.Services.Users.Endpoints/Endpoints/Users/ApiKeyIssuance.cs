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
    [ReturnsResultCodes(91010)]
    [ReturnsResultCodeRange(21300, 21305)]
    public static Result<IReadOnlyList<AuthorizationDetail>> Admit(ClaimsPrincipal creator, JsonElement? requested, ILogger<CreateApiKeyEndpointBase> logger)
    {
        if (requested is not { ValueKind: not JsonValueKind.Null and not JsonValueKind.Undefined } stated)
            return Result<IReadOnlyList<AuthorizationDetail>>.Succeeded([]);

        var asked = AuthorizationDetailsJson.Read(stated.GetRawText(), logger);
        if (!asked.HasSucceeded(out var askedValues) || askedValues!.Count == 0)
            return asked;

        // Why not Narrow alone: it answers everything granted when nothing is asked for; a key given no details is answered above, with none.
        var held = AuthorizationDetailClaims.Read(creator, logger);
        return held.HasSucceeded(out var heldValues) ? AuthorizationDetailsGrant.Narrow(heldValues!, askedValues!, logger) : held;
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
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<ApiKeyIssued>> Mint<TOwner>(
        IApiKeyKind kind, IServiceProvider services, Guid userId, string userName, string label, DateTime? expiresAt,
        IReadOnlyList<AuthorizationDetail> details, ILogger<TOwner> logger, CancellationToken cancellationToken = default)
    {
        // The store is asked for before anything is minted, so a host without one refuses a key with details and mints nothing.
        Result<IApiKeyAuthorizationDetailStore>? store = details.Count == 0 ? null : (Result<IApiKeyAuthorizationDetailStore>?)Store(services, logger);
        if (store is { IsSuccess: false } refused)
            return refused.PassUp<ApiKeyIssued>();

        var minted = await kind.Mint(
            services,
            new ApiKeyMint { UserId = userId, UserName = userName, Label = label, ExpiresAt = expiresAt, StatesAuthorizationDetails = details.Count > 0 },
            cancellationToken).ConfigureAwait(false);
        if (!minted.HasSucceeded(out var mintedValue) || mintedValue is null)
            return minted.PassUp<ApiKeyIssued>();

        if (store is { } storedStore && storedStore.HasSucceeded(out var storeValue) && storeValue is not null)
        {
            var stored = await storeValue.Store(mintedValue.KeyId, details, cancellationToken).ConfigureAwait(false);
            if (!stored.IsSuccess)
                return await Withdraw(kind, services, userId, mintedValue.KeyId, stored, logger, cancellationToken).ConfigureAwait(false);
        }

        return Result<ApiKeyIssued>.Succeeded(new ApiKeyIssued
        {
            KeyId = mintedValue.KeyId,
            Kind = kind.Name,
            Label = mintedValue.Label,
            RawKey = mintedValue.RawKey,
            Prefix = mintedValue.Prefix,
            ExpiresAt = expiresAt,
            AuthorizationDetails = Json(details),
        });
    }

    /// <summary>Every key a user holds, of every kind, each with its authorization details.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="services">The request's services.</param>
    /// <param name="userId">The user.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>
    /// The keys; a kind that cannot list its keys, or a key whose details cannot be read, fails the read, since a list without them would say the
    /// user holds none, or a key reaches more than it does.
    /// </returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<List<ApiKeyState>>> List<TOwner>(
        IServiceProvider services, Guid userId, ILogger<TOwner> logger, CancellationToken cancellationToken = default)
    {
        var store = Store(services, logger);
        if (!store.HasSucceeded(out var storeValue))
            return store.PassUp<List<ApiKeyState>>();

        var keys = new List<ApiKeyState>();
        foreach (var kind in ApiKeyKinds.All())
        {
            var held = await kind.List(services, userId, cancellationToken).ConfigureAwait(false);
            if (!held.HasSucceeded(out var heldValue) || heldValue is null)
                return held.PassUp<List<ApiKeyState>>();

            foreach (var key in heldValue)
            {
                var details = await storeValue!.Read(key.KeyId, cancellationToken).ConfigureAwait(false);
                if (!details.HasSucceeded(out var detailValues))
                    return details.Caused(UserEndpointLog<TOwner>.ApiKeyDetailsNotListed(logger, kind.Name, key.KeyId)).PassUp<List<ApiKeyState>>();

                keys.Add(new ApiKeyState
                {
                    KeyId = key.KeyId,
                    Kind = kind.Name,
                    Label = key.Label,
                    Prefix = key.Prefix,
                    CreatedAt = key.CreatedAt,
                    ExpiresAt = key.ExpiresAt,
                    LastUsedAt = key.LastUsedAt,
                    AuthorizationDetails = Json(detailValues!),
                });
            }
        }

        return Result<List<ApiKeyState>>.Succeeded(keys);
    }

    // The store of every key's details, or the failure that the host registers none.
    [ReturnsResultCodes(91056)]
    private static Result<IApiKeyAuthorizationDetailStore> Store<TOwner>(IServiceProvider services, ILogger<TOwner> logger)
        => services.GetService(typeof(IApiKeyAuthorizationDetailStore)) is IApiKeyAuthorizationDetailStore store
            ? Result<IApiKeyAuthorizationDetailStore>.Succeeded(store)
            : Failure.From(UserEndpointLog<TOwner>.ApiKeyAuthorizationDetailStoreMissing(logger));

    // A key whose details could not be stored is revoked; the store's failure is passed on whole, with what became of the key after it.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<ApiKeyIssued>> Withdraw<TOwner>(
        IApiKeyKind kind, IServiceProvider services, Guid userId, Guid keyId, Result notStored, ILogger<TOwner> logger, CancellationToken cancellationToken)
    {
        var revoked = await kind.Revoke(services, userId, keyId, cancellationToken).ConfigureAwait(false);
        Result withdrawn = revoked.IsSuccess
            ? notStored.Caused(UserEndpointLog<TOwner>.ApiKeyDetailsNotStoredKeyRevoked(logger, kind.Name, keyId))
            : Failure.Combine([notStored, revoked.Caused(UserEndpointLog<TOwner>.ApiKeyDetailsNotStoredKeyNotRevoked(logger, kind.Name, keyId))]);
        return withdrawn.PassUp<ApiKeyIssued>();
    }

    // The details as the RFC 9396 JSON array an answer carries: [] for a key that has none.
    private static JsonElement Json(IReadOnlyList<AuthorizationDetail> details)
    {
        using var document = JsonDocument.Parse(AuthorizationDetailsJson.Write(details));
        return document.RootElement.Clone();
    }
}
