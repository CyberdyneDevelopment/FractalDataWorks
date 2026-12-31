using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Identity.Abstractions;
using Fdw.Services.Identity.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Identity;

/// <summary>
/// In-memory, expiry-aware cache of issued identity tokens.
/// </summary>
/// <remarks>
/// <para>
/// Tokens are held in memory only and never persisted. A token is a bearer credential; writing one
/// anywhere durable creates a longer-lived secret than the static one this domain exists to remove.
/// </para>
/// <para>
/// Acquisition is serialized per cache key so that a burst of outbound calls arriving with no live
/// token results in one acquisition rather than one per call. Without this the identity provider
/// sees a thundering herd at exactly the moment a token ages out.
/// </para>
/// </remarks>
public sealed class IdentityTokenCache : IIdentityTokenCache
{
    private readonly ILogger<IdentityTokenCache> _logger;
    private readonly TimeSpan _refreshSkew;
    private readonly ConcurrentDictionary<string, IssuedIdentityToken> _tokens = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = new(StringComparer.Ordinal);

    /// <summary>Initializes a new instance of the <see cref="IdentityTokenCache"/> class.</summary>
    /// <param name="logger">The logger for this cache.</param>
    /// <param name="refreshSkew">How long before actual expiry a token stops being served.</param>
    public IdentityTokenCache(ILogger<IdentityTokenCache> logger, TimeSpan refreshSkew)
    {
        _logger = logger ?? NullLogger<IdentityTokenCache>.Instance;
        _refreshSkew = refreshSkew;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IssuedIdentityToken>> GetOrAcquire(
        IdentityTokenKey key,
        Func<CancellationToken, Task<Result<IssuedIdentityToken>>> acquire,
        CancellationToken cancellationToken = default)
    {
        if (acquire is null)
            return Failure.From(IdentityLog<IdentityTokenCache>.ConfigurationValueMissing(_logger, key.IdentityName, nameof(acquire)));

        if (TryServe(key, out var cached))
            return Result<IssuedIdentityToken>.Succeeded(cached);

        IdentityLog<IdentityTokenCache>.TokenCacheMiss(_logger, key.IdentityName, key.Request.Audience);

        var gate = _gates.GetOrAdd(key.Value, _ => new SemaphoreSlim(1, 1));
        if (gate.CurrentCount == 0)
            IdentityLog<IdentityTokenCache>.AwaitingInFlightAcquisition(_logger, key.IdentityName, key.Request.Audience);

        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (TryServe(key, out var justAcquired))
                return Result<IssuedIdentityToken>.Succeeded(justAcquired);

            var result = await acquire(cancellationToken).ConfigureAwait(false);
            if (result.HasSucceeded(out var issued) && issued is { })
                _tokens[key.Value] = issued;

            return result;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <inheritdoc/>
    public void Invalidate(IdentityTokenKey key)
    {
        if (_tokens.TryRemove(key.Value, out _))
            IdentityLog<IdentityTokenCache>.TokenCacheInvalidated(_logger, key.IdentityName, key.Request.Audience);
    }

    private bool TryServe(IdentityTokenKey key, out IssuedIdentityToken token)
    {
        if (_tokens.TryGetValue(key.Value, out var candidate)
            && candidate.IsUsableAt(DateTimeOffset.UtcNow, _refreshSkew))
        {
            IdentityLog<IdentityTokenCache>.TokenServedFromCache(_logger, key.IdentityName, key.Request.Audience, candidate.ExpiresAt);
            token = candidate;
            return true;
        }

        token = null!;
        return false;
    }
}
