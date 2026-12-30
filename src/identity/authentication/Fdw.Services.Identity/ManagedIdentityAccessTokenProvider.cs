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
/// An identity that is not configured, cannot be read or gets no token is a failure, and the call is not sent (FDW-10743).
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
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<string>> GetAccessToken(CancellationToken cancellationToken = default)
    {
        // Why the identity is read first, on every call: the cache entry belongs to the identity row this session was
        // allowed to read (FDW-9266), so its key is made from that row's id and never from the name, which another
        // tenant may hold as well (FDW-9304).
        var service = await _identities.Get(_configurationName, cancellationToken).ConfigureAwait(false);

        if (service.IsCancelled)
            return service.PassUp<string>();

        if (!service.HasSucceeded(out var identity))
            return service.Caused(IdentityLog<ManagedIdentityAccessTokenProvider>.OutboundTokenNotObtained(_logger, _configurationName, service.CurrentMessage ?? string.Empty)).PassUp<string>();

        if (identity is null)
            return Failure.From(IdentityLog<ManagedIdentityAccessTokenProvider>.ConfigurationNotFound(_logger, _configurationName));

        if (identity.IdentityId == Guid.Empty)
            return Failure.From(IdentityLog<ManagedIdentityAccessTokenProvider>.ConfigurationValueMissing(_logger, _configurationName, nameof(IIdentityService.IdentityId)));

        var key = new IdentityTokenKey(identity.IdentityId, _configurationName, _request);
        _key = key;

        var acquired = await _cache.GetOrAcquire(
            key,
            ct => identity.Acquire(_request, ct),
            cancellationToken).ConfigureAwait(false);

        if (acquired.IsCancelled)
            return acquired.PassUp<string>();

        // An identity that gets no token is a failure too: the client is configured to prove who it is.
        if (!acquired.HasSucceeded(out var token) || token is null)
            return acquired.Caused(IdentityLog<ManagedIdentityAccessTokenProvider>.OutboundTokenNotObtained(_logger, _configurationName, acquired.CurrentMessage ?? string.Empty)).PassUp<string>();

        IdentityLog<ManagedIdentityAccessTokenProvider>.OutboundTokenAttached(_logger, _configurationName, _request.Audience);
        return Result<string>.Succeeded(token.Value);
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
