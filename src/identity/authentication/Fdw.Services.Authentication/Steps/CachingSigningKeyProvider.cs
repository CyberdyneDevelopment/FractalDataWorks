using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Steps;
using Fdw.Services.Authentication.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Tokens;

namespace Fdw.Services.Authentication.Steps;

/// <summary>
/// Fetches and caches an authority's published signing keys.
/// </summary>
/// <remarks>
/// <para>
/// Keys rotate, and a cache that only expires on a timer means a rotation blinds verification until
/// it does — twelve hours on Microsoft's defaults, during which every login fails. So the cache also
/// refreshes on demand when a caller reports that nothing it holds verified, rate-limited so a flood
/// of bad tokens cannot turn into a flood of fetches.
/// </para>
/// </remarks>
public sealed class CachingSigningKeyProvider : ISigningKeyProvider
{
    private readonly ConcurrentDictionary<Uri, CacheEntry> _cache = [];
    private readonly HttpClient _http;
    private readonly TimeSpan _lifetime;
    private readonly TimeSpan _minimumRefreshInterval;
    private readonly ILogger<CachingSigningKeyProvider> _logger;

    /// <summary>Initializes a new instance of the <see cref="CachingSigningKeyProvider"/> class.</summary>
    /// <param name="http">Fetches the key document.</param>
    /// <param name="lifetime">How long keys are held before a scheduled refresh.</param>
    /// <param name="minimumRefreshInterval">The floor between forced refreshes.</param>
    /// <param name="logger">The logger.</param>
    public CachingSigningKeyProvider(
        HttpClient http,
        TimeSpan lifetime,
        TimeSpan minimumRefreshInterval,
        ILogger<CachingSigningKeyProvider>? logger = null)
    {
        _http = http;
        _lifetime = lifetime;
        _minimumRefreshInterval = minimumRefreshInterval;
        _logger = logger ?? NullLogger<CachingSigningKeyProvider>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(91172, 91174)]
    public async Task<Result<IReadOnlyCollection<SecurityKey>>> Current(
        Uri jwksUri, CancellationToken cancellationToken = default)
    {
        if (jwksUri is null)
            return Failure.From(SigningKeyLog<CachingSigningKeyProvider>.UriMissing(_logger));

        if (_cache.TryGetValue(jwksUri, out var entry) && entry.FetchedAt.Add(_lifetime) > DateTimeOffset.UtcNow)
        {
            SigningKeyLog<CachingSigningKeyProvider>.ServedFromCache(_logger, jwksUri.ToString());
            return Result<IReadOnlyCollection<SecurityKey>>.Succeeded(entry.Keys);
        }

        return await Fetch(jwksUri, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Forces a refresh, for when nothing currently held verified a signature.</summary>
    /// <param name="jwksUri">Where the authority publishes its keys.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <remarks>
    /// Rate-limited: without a floor, a stream of tokens signed by a key that will never exist turns
    /// into a stream of requests at the identity provider, which is a denial of service anyone can
    /// trigger by sending rubbish.
    /// </remarks>
    [ReturnsResultCodeRange(91172, 91173)]
    public async Task<Result<IReadOnlyCollection<SecurityKey>>> Refresh(
        Uri jwksUri, CancellationToken cancellationToken = default)
    {
        if (_cache.TryGetValue(jwksUri, out var entry)
            && entry.FetchedAt.Add(_minimumRefreshInterval) > DateTimeOffset.UtcNow)
        {
            SigningKeyLog<CachingSigningKeyProvider>.RefreshThrottled(_logger, jwksUri.ToString());
            return Result<IReadOnlyCollection<SecurityKey>>.Succeeded(entry.Keys);
        }

        return await Fetch(jwksUri, cancellationToken).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(91172, 91173)]
    private async Task<Result<IReadOnlyCollection<SecurityKey>>> Fetch(
        Uri jwksUri, CancellationToken cancellationToken)
    {
        try
        {
            var document = await _http.GetStringAsync(jwksUri, cancellationToken).ConfigureAwait(false);
            var keys = new JsonWebKeySet(document).GetSigningKeys();

            if (keys.Count == 0)
                return Failure.From(SigningKeyLog<CachingSigningKeyProvider>.NoKeysPublished(_logger, jwksUri.ToString()));

            _cache[jwksUri] = new CacheEntry([.. keys], DateTimeOffset.UtcNow);
            SigningKeyLog<CachingSigningKeyProvider>.Fetched(_logger, jwksUri.ToString(), keys.Count);

            return Result<IReadOnlyCollection<SecurityKey>>.Succeeded([.. keys]);
        }
        catch (HttpRequestException ex)
        {
            return Failure.From(SigningKeyLog<CachingSigningKeyProvider>.FetchFailed(_logger, jwksUri.ToString(), ex.GetType().Name));
        }
    }

    private sealed record CacheEntry(IReadOnlyCollection<SecurityKey> Keys, DateTimeOffset FetchedAt);
}
