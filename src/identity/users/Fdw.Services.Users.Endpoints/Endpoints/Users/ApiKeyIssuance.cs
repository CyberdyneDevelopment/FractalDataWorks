using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Methods;
using Fdw.Services.Users.Clients.Models;

namespace Fdw.Services.Users.Endpoints;

/// <summary>
/// What the key routes do with a user's API keys of any kind (FDW-8372): each asks the kind, so a route holds no service of a kind's and
/// no branch on one, and a kind added later is minted and listed with no change here.
/// </summary>
internal static class ApiKeyIssuance
{
    /// <summary>The names of every kind a key may be, for a refusal of a name that is none of them.</summary>
    /// <returns>The names, in order.</returns>
    public static string KindNames() => string.Join(", ", ApiKeyKinds.All().Select(kind => kind.Name).Order(StringComparer.Ordinal));

    /// <summary>Mints a key of a kind and answers it as the routes do; the raw key is in the answer once.</summary>
    /// <param name="kind">The key's kind.</param>
    /// <param name="services">The request's services.</param>
    /// <param name="mint">The user and the key's label and expiry.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The key minted, or the kind's failure.</returns>
    public static async Task<IGenericResult<ApiKeyIssued>> Mint(
        IApiKeyKind kind, IServiceProvider services, ApiKeyMint mint, CancellationToken cancellationToken = default)
    {
        var minted = await kind.Mint(services, mint, cancellationToken).ConfigureAwait(false);
        if (!minted.IsSuccess || minted.Value is null)
            return minted.ToNewResult<ApiKeyIssued>();

        return GenericResult<ApiKeyIssued>.Success(new ApiKeyIssued
        {
            KeyId = minted.Value.KeyId,
            Kind = kind.Name,
            Label = minted.Value.Label,
            RawKey = minted.Value.RawKey,
            Prefix = minted.Value.Prefix,
            ExpiresAt = mint.ExpiresAt,
        });
    }

    /// <summary>Every key a user holds, of every kind.</summary>
    /// <param name="services">The request's services.</param>
    /// <param name="userId">The user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The keys; a kind that cannot list its keys fails the read, since a list without them would say the user holds none.</returns>
    public static async Task<IGenericResult<List<ApiKeyState>>> List(
        IServiceProvider services, Guid userId, CancellationToken cancellationToken = default)
    {
        var keys = new List<ApiKeyState>();
        foreach (var kind in ApiKeyKinds.All())
        {
            var held = await kind.List(services, userId, cancellationToken).ConfigureAwait(false);
            if (!held.IsSuccess || held.Value is null)
                return held.ToNewResult<List<ApiKeyState>>();

            keys.AddRange(held.Value.Select(key => new ApiKeyState
            {
                KeyId = key.KeyId,
                Kind = kind.Name,
                Label = key.Label,
                Prefix = key.Prefix,
                CreatedAt = key.CreatedAt,
                ExpiresAt = key.ExpiresAt,
                LastUsedAt = key.LastUsedAt,
            }));
        }

        return GenericResult<List<ApiKeyState>>.Success(keys);
    }
}
