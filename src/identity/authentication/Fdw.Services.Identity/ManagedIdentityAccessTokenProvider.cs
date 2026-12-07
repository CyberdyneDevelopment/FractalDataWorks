using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.ServiceTypes;
using Fdw.Services.Identity.Abstractions;
using Fdw.Services.Identity.Logging;
using Fdw.Web.Http.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Identity;

/// <summary>
/// Supplies outgoing HTTP calls with a token proving this service's own identity, by bridging
/// <see cref="IIdentityService"/> onto the <see cref="IAccessTokenProvider"/> seam that
/// <c>BearerTokenHandler</c> already calls for every FDW typed client.
/// </summary>
/// <remarks>
/// <para>
/// Registering this is the whole integration: no call site changes, because every typed client
/// already goes through the seam.
/// </para>
/// <para>
/// <b>This does not replace user-token forwarding.</b> <c>InstanceAccessTokenProvider</c>
/// forwards the signed-in user's token on purpose, so downstream
/// authorization runs as the real user. Substituting a service identity there would widen authority
/// rather than narrow it. Register this one only on clients whose calls have no user in the loop —
/// scheduled dispatches, background reconciliation, CI-initiated work.
/// </para>
/// <para>
/// The seam returns <c>Task&lt;string?&gt;</c>, so a failure cannot carry its reason across it. Every
/// failure is therefore logged here with the reason intact before the null is returned; the reason
/// survives in the log even though the signature cannot express it. Reshaping the seam to return
/// <c>IGenericResult</c> is deliberately out of scope — it is shared with in-flight work.
/// </para>
/// </remarks>
public sealed class ManagedIdentityAccessTokenProvider : IAccessTokenProvider
{
    private readonly IIdentityServiceProvider _identities;
    private readonly IIdentityTokenCache _cache;
    private readonly ILogger<ManagedIdentityAccessTokenProvider> _logger;
    private readonly string _configurationName;
    private readonly IdentityTokenRequest _request;
    private IdentityTokenKey? _key;

    /// <summary>
    /// Initializes a new instance of the <see cref="ManagedIdentityAccessTokenProvider"/> class.
    /// </summary>
    /// <param name="identities">Provider resolving the identity service by configuration name.</param>
    /// <param name="cache">The token cache shared across this process.</param>
    /// <param name="configurationName">The identity configuration this client authenticates as.</param>
    /// <param name="request">The audience and scopes this client needs a token for.</param>
    /// <param name="logger">The logger for this bridge.</param>
    /// <exception cref="ArgumentException">Thrown when <paramref name="configurationName"/> is null, empty, or whitespace.</exception>
    public ManagedIdentityAccessTokenProvider(
        IIdentityServiceProvider identities,
        IIdentityTokenCache cache,
        string configurationName,
        IdentityTokenRequest request,
        ILogger<ManagedIdentityAccessTokenProvider>? logger = null)
    {
        if (string.IsNullOrWhiteSpace(configurationName))
            throw new ArgumentException("A managed identity token provider must name the identity configuration it authenticates as.", nameof(configurationName));

        _identities = identities;
        _cache = cache;
        _request = request;
        _configurationName = configurationName;
        _logger = logger ?? NullLogger<ManagedIdentityAccessTokenProvider>.Instance;
    }

    /// <inheritdoc/>
    public async Task<string?> GetAccessToken(CancellationToken cancellationToken = default)
    {
        // Why the identity is read first, on every call: the cache entry belongs to the identity row this session was
        // allowed to read (FDW-9266), so its key is made from that row's id and never from the name, which another
        // tenant may hold as well (FDW-9304).
        var service = await _identities.Get(_configurationName, cancellationToken).ConfigureAwait(false);

        if (service.IsFailure)
            return null;

        if (service.Value is not { } identity)
        {
            IdentityLog.ConfigurationNotFound(_logger, _configurationName);
            return null;
        }

        if (identity.IdentityId == Guid.Empty)
        {
            IdentityLog.ConfigurationValueMissing(_logger, _configurationName, nameof(IIdentityService.IdentityId));
            return null;
        }

        var key = new IdentityTokenKey(identity.IdentityId, _configurationName, _request);
        _key = key;

        var acquired = await _cache.GetOrAcquire(
            key,
            ct => identity.Acquire(_request, ct),
            cancellationToken).ConfigureAwait(false);

        if (acquired.IsFailure || acquired.Value is not { } token)
            return null;

        IdentityLog.OutboundTokenAttached(_logger, _configurationName, _request.Audience);
        return token.Value;
    }

    /// <summary>
    /// Drops this client's cached token so the next call acquires a fresh one.
    /// </summary>
    /// <remarks>
    /// Call this when a peer rejects a token that had not reached its expiry — the provider may have
    /// revoked it, and the cache would otherwise keep serving a token known to fail until the clock
    /// catches up.
    /// </remarks>
    public void InvalidateCachedToken()
    {
        if (_key is { } key)
            _cache.Invalidate(key);
    }
}
