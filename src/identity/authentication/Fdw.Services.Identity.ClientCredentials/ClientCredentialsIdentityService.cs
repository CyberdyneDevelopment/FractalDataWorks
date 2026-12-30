using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Identity.Abstractions;
using Fdw.Services.Identity.Logging;
using Fdw.ServiceTypes;
using Fdw.Services.SecretManagers;
using Fdw.Services.SecretManagers.Abstractions;
using Fdw.Services.SecretManagers.Commands;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Identity.ClientCredentials;

/// <summary>
/// Proves this service's identity with an OAuth 2.0 client-credentials grant (RFC 6749 §4.4) against
/// any conforming token endpoint. FDW's own OpenIddict authorization server is the usual target.
/// </summary>
/// <remarks>
/// The client secret is resolved through <c>ISecretManager</c> at acquisition time and never held on
/// this instance. Holding it in a field would keep a long-lived credential in process memory for the
/// life of the service, which is a worse exposure than the per-acquisition read it replaces.
/// </remarks>
public sealed class ClientCredentialsIdentityService
    : IdentityServiceBase<ClientCredentialsConfiguration, ClientCredentialsIdentityService>
{
    private readonly OAuth2TokenEndpointClient _tokenEndpoint;
    private readonly ISecretManagerProvider _secretManagers;
    private readonly IAuthenticationContextAccessor _authenticationContext;

    /// <summary>
    /// Initializes a new instance of the <see cref="ClientCredentialsIdentityService"/> class.
    /// </summary>
    /// <param name="logger">The logger for this service.</param>
    /// <param name="configuration">The typed configuration body for this identity.</param>
    /// <param name="tokenEndpoint">The shared token-endpoint client.</param>
    /// <param name="secretManagers">Provider resolving the named secret manager that holds this identity's client secret.</param>
    /// <param name="authenticationContext">The ambient caller, set to the platform's scope for the lookup of the secret manager the stated reference names (FDW-9246).</param>
    public ClientCredentialsIdentityService(
        ILogger<ClientCredentialsIdentityService>? logger,
        ClientCredentialsConfiguration configuration,
        OAuth2TokenEndpointClient tokenEndpoint,
        ISecretManagerProvider secretManagers,
        IAuthenticationContextAccessor authenticationContext)
        : base(logger, configuration)
    {
        _tokenEndpoint = tokenEndpoint;
        _secretManagers = secretManagers;
        _authenticationContext = authenticationContext;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<IssuedIdentityToken>> Acquire(
        IdentityTokenRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
            return Failure.From(IdentityLog<ClientCredentialsIdentityService>.ConfigurationValueMissing(Logger, Name, nameof(request)));

        // NO FALLBACKS: every one of these is required to reach the authorization server at all. A
        // missing value is reported by name and fails, never substituted.
        if (Configuration.TokenEndpoint is not { Length: > 0 } tokenEndpoint)
            return Failure.From(IdentityLog<ClientCredentialsIdentityService>.ConfigurationValueMissing(Logger, Name, nameof(Configuration.TokenEndpoint)));
        if (Configuration.Issuer is not { Length: > 0 } issuer)
            return Failure.From(IdentityLog<ClientCredentialsIdentityService>.ConfigurationValueMissing(Logger, Name, nameof(Configuration.Issuer)));
        if (Configuration.ClientId is not { Length: > 0 } clientId)
            return Failure.From(IdentityLog<ClientCredentialsIdentityService>.ConfigurationValueMissing(Logger, Name, nameof(Configuration.ClientId)));
        if (Configuration.SecretManagerName is not { Length: > 0 } secretManagerName)
            return Failure.From(IdentityLog<ClientCredentialsIdentityService>.ConfigurationValueMissing(Logger, Name, nameof(Configuration.SecretManagerName)));
        if (Configuration.SecretKeyName is not { Length: > 0 } secretKeyName)
            return Failure.From(IdentityLog<ClientCredentialsIdentityService>.ConfigurationValueMissing(Logger, Name, nameof(Configuration.SecretKeyName)));

        // A reference no platform administrator stated is not read: the secret goes to the token endpoint only for a reference an administrator stated (FDW-9223).
        var attested = SecretReferenceReservation.RefuseAtUse(Name, Configuration, Logger);
        if (!attested.IsSuccess)
            return attested.PassUp<IssuedIdentityToken>();

        IdentityLog<ClientCredentialsIdentityService>.AcquiringToken(Logger, Name, "ClientCredentials", request.Audience);

        // The reference was attested above, so a platform administrator stated it: its manager is looked up and its secret read in the platform's scope (FDW-9246).
        var secretManager = await _secretManagers.Resolve(_authenticationContext, secretManagerName, cancellationToken).ConfigureAwait(false);
        if (!secretManager.HasSucceeded(out var secretManagerValue) || secretManagerValue is null)
            return secretManager.PassUp<IssuedIdentityToken>();

        var secret = await secretManagerValue
            .ExecuteInPlatformScope(_authenticationContext, GetSecretManagerCommand.Latest(container: null, secretKey: secretKeyName), cancellationToken)
            .ConfigureAwait(false);
        if (!secret.HasSucceeded(out var secretValue) || secretValue is null)
            return secret.PassUp<IssuedIdentityToken>();

        IdentityLog<ClientCredentialsIdentityService>.ClientSecretResolved(Logger, Name, secretManagerName);

        using var clientSecretValue = secretValue;
        if (clientSecretValue.GetStringValue() is not { Length: > 0 } clientSecret)
            return Failure.From(IdentityLog<ClientCredentialsIdentityService>.ConfigurationValueMissing(Logger, Name, secretKeyName));

        return await _tokenEndpoint.Exchange(
            Name,
            tokenEndpoint,
            issuer,
            request,
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["client_id"] = clientId,
                ["client_secret"] = clientSecret,
            },
            cancellationToken).ConfigureAwait(false);
    }
}
