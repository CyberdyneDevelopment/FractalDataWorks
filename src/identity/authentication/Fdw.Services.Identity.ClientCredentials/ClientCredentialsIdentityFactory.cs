using System;
using System.Net.Http;
using Fdw.Abstractions;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.ServiceTypes;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Identity.Abstractions;
using Fdw.Services.Identity.Logging;
using Fdw.Services.SecretManagers;
using Fdw.Services.SecretManagers.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Conventions;

namespace Fdw.Services.Identity.ClientCredentials;

/// <summary>
/// Builds <see cref="ClientCredentialsIdentityService"/> instances from a resolved
/// <c>IIdentityServiceImplementationConfiguration</c> header whose <c>Configuration</c> property carries the
/// composed <see cref="ClientCredentialsConfiguration"/> typed body.
/// </summary>
/// <remarks>
/// This factory takes no identity provider. It is resolved from inside the scoped resolver lambda for
/// this domain's own provider, so depending on that provider here would re-enter a lambda whose cache
/// entry is not published yet — which does not throw, it hangs the host silently (FDW-615). The
/// secret-manager provider it does take belongs to a DIFFERENT domain, and is taken as a
/// <see cref="Lazy{T}"/> so that even that resolution happens after the container is built rather
/// than while this domain's own resolver lambda is still running.
/// </remarks>
internal sealed class ClientCredentialsIdentityFactory
    : IClientCredentialsIdentityFactory
{
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<ClientCredentialsIdentityFactory> _logger;
    private readonly HttpClient _http;
    private readonly ISecretManagerProvider _secretManagers;
    private readonly IAuthenticationContextAccessor _authenticationContext;

    /// <summary>Initializes a new instance of the <see cref="ClientCredentialsIdentityFactory"/> class.</summary>
    /// <param name="loggerFactory">The logger factory for created services.</param>
    /// <param name="http">The HTTP client used to reach the authorization server's token endpoint.</param>
    /// <param name="secretManagers">Provider resolving the named secret manager holding the client secret.</param>
    /// <param name="authenticationContext">The ambient caller the services it creates set to the platform's scope for the lookup of that manager.</param>
    public ClientCredentialsIdentityFactory(
        ILoggerFactory? loggerFactory,
        HttpClient http,
        ISecretManagerProvider secretManagers,
        IAuthenticationContextAccessor authenticationContext)
    {
        _loggerFactory = loggerFactory ?? NullLoggerFactory.Instance;
        _logger = _loggerFactory.CreateLogger<ClientCredentialsIdentityFactory>();
        _http = http;
        _secretManagers = secretManagers;
        _authenticationContext = authenticationContext;
    }

    /// <inheritdoc />
    [ReturnsResultCodes(61000, 61002)]
    public Result<IIdentityService> Create(IIdentityServiceImplementationConfiguration configuration)
    {
        if (configuration is null)
            return Failure.From(IdentityLog<ClientCredentialsIdentityFactory>.ConfigurationNotFound(_logger, "(null)"));

        if (configuration is not ClientCredentialsConfiguration typed)
            return Failure.From(IdentityLog<ClientCredentialsIdentityFactory>.TypedBodyMissing(_logger, configuration.GetType().Name, "ClientCredentials"));

        return Result<IIdentityService>.Succeeded(new ClientCredentialsIdentityService(
                _loggerFactory.CreateLogger<ClientCredentialsIdentityService>(),
                typed,
                new OAuth2TokenEndpointClient(_http, _loggerFactory.CreateLogger<OAuth2TokenEndpointClient>()),
                _secretManagers,
                _authenticationContext));
    }

    /// <inheritdoc />
    [ReturnsResultCodes(61000, 61002)]
    public Result<IIdentityService> Create(IGenericConfiguration configuration)
        => configuration is IIdentityServiceImplementationConfiguration implementation
            ? Create(implementation)
            : Failure.From(IdentityLog<ClientCredentialsIdentityFactory>.TypedBodyMissing(_logger, configuration?.GetType().Name ?? LogPlaceholders.Null, "ClientCredentials"));

    /// <inheritdoc />
    [ReturnsResultCodes(61000, 61002, 91002, 91010)]
    public Result<T> Create<T>(IGenericConfiguration configuration) where T : IGenericService
    {
        var result = Create(configuration);
        if (!result.HasSucceeded(out var resultValue))
            return result.PassUp<T>();

        return resultValue is T typed
            ? Result<T>.Succeeded(typed)
            : Failure.From(IdentityLog<ClientCredentialsIdentityFactory>.ResultTypeMismatch(_logger, typeof(T).Name, nameof(ClientCredentialsIdentityService)));
    }

    /// <inheritdoc />
    [ReturnsResultCodes(61000, 61002, 91010)]
    Result<IGenericService> IServiceFactory.Create(IGenericConfiguration configuration)
    {
        var result = Create(configuration);
        // Why the null check (FDW-8212): a None of a type that can hold null answers HasSucceeded with null, and PassUp keeps it a None.
        return result.HasSucceeded(out var resultValue) && resultValue is not null
            ? Result<IGenericService>.Succeeded(resultValue)
            : result.PassUp<IGenericService>();
    }
}
