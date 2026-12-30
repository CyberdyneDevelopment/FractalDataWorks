using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Identity.Abstractions;
using Fdw.Services.Identity.Logging;
using Fdw.Services.Identity.JwtAssertion.Assertions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Identity.JwtAssertion;

/// <summary>
/// Proves this workload's identity by presenting an assertion an external OIDC issuer
/// already minted for it (RFC 7523 client assertion), which the authorization server validates against that
/// issuer's published keys.
/// </summary>
/// <remarks>
/// No static secret is involved at any point. The assertion is read fresh on every acquisition
/// because the platform that mints it rotates it in place — holding one would pin the first
/// assertion and start failing silently once it expired.
/// </remarks>
public sealed class JwtAssertionIdentityService
    : IdentityServiceBase<JwtAssertionConfiguration, JwtAssertionIdentityService>
{
    private const string JwtBearerAssertionType = "urn:ietf:params:oauth:client-assertion-type:jwt-bearer";

    private readonly OAuth2TokenEndpointClient _tokenEndpoint;

    /// <summary>
    /// Initializes a new instance of the <see cref="JwtAssertionIdentityService"/> class.
    /// </summary>
    /// <param name="logger">The logger for this service.</param>
    /// <param name="configuration">The typed configuration body for this identity.</param>
    /// <param name="tokenEndpoint">The shared token-endpoint client.</param>
    public JwtAssertionIdentityService(
        ILogger<JwtAssertionIdentityService>? logger,
        JwtAssertionConfiguration configuration,
        OAuth2TokenEndpointClient tokenEndpoint)
        : base(logger, configuration)
    {
        _tokenEndpoint = tokenEndpoint;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 29999)]
    [ReturnsResultCodeRange(60000, 79999)]
    [ReturnsResultCodeRange(90000, 99999)]
    public override async Task<Result<IssuedIdentityToken>> Acquire(
        IdentityTokenRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
            return Failure.From(IdentityLog<JwtAssertionIdentityService>.ConfigurationValueMissing(Logger, Name, nameof(request)));

        // NO FALLBACKS: every one of these is required to reach the provider at all. A missing value
        // is reported by name and fails, never substituted.
        if (Configuration.TokenEndpoint is not { Length: > 0 } tokenEndpoint)
            return Failure.From(IdentityLog<JwtAssertionIdentityService>.ConfigurationValueMissing(Logger, Name, nameof(Configuration.TokenEndpoint)));
        if (Configuration.Issuer is not { Length: > 0 } issuer)
            return Failure.From(IdentityLog<JwtAssertionIdentityService>.ConfigurationValueMissing(Logger, Name, nameof(Configuration.Issuer)));
        if (Configuration.ClientId is not { Length: > 0 } clientId)
            return Failure.From(IdentityLog<JwtAssertionIdentityService>.ConfigurationValueMissing(Logger, Name, nameof(Configuration.ClientId)));
        if (Configuration.AssertionSource is not { Length: > 0 } assertionSource)
            return Failure.From(IdentityLog<JwtAssertionIdentityService>.ConfigurationValueMissing(Logger, Name, nameof(Configuration.AssertionSource)));
        if (Configuration.AssertionLocation is not { Length: > 0 } assertionLocation)
            return Failure.From(IdentityLog<JwtAssertionIdentityService>.ConfigurationValueMissing(Logger, Name, nameof(Configuration.AssertionLocation)));

        IdentityLog<JwtAssertionIdentityService>.AcquiringToken(Logger, Name, "JwtAssertion", request.Audience);

        var source = FederatedAssertionSources.ByName(assertionSource);
        if (source == FederatedAssertionSources.NotFound)
            return Failure.From(IdentityLog<JwtAssertionIdentityService>.ConfigurationValueMissing(Logger, Name, nameof(Configuration.AssertionSource)));

        var assertion = source.Read(Name, assertionLocation, Logger);
        if (!assertion.HasSucceeded(out var assertionRead) || assertionRead is not { Length: > 0 } assertionValue)
            return assertion.PassUp<IssuedIdentityToken>();

        IdentityLog<JwtAssertionIdentityService>.AssertionLocated(Logger, Name, assertionSource, assertionLocation);

        return await _tokenEndpoint.Exchange(
            Name,
            tokenEndpoint,
            issuer,
            request,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["client_id"] = clientId,
                ["client_assertion_type"] = JwtBearerAssertionType,
                ["client_assertion"] = assertionValue,
            },
            cancellationToken).ConfigureAwait(false);
    }
}
