using System;
using System.Net.Http;
using Fdw.Abstractions;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Identity.Abstractions;
using Fdw.Services.Identity.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Conventions;

namespace Fdw.Services.Identity.JwtAssertion;

/// <summary>
/// Builds <see cref="JwtAssertionIdentityService"/> instances from a resolved
/// <c>IIdentityServiceImplementationConfiguration</c> header whose <c>Configuration</c> property carries the
/// composed <see cref="JwtAssertionConfiguration"/> typed body.
/// </summary>
/// <remarks>
/// Takes no secret manager: this mechanism has no secret to resolve, which is the whole point of it.
/// It also takes no identity provider, for the re-entrancy reason described on
/// <c>ClientCredentialsIdentityFactory</c>.
/// </remarks>
internal sealed class JwtAssertionIdentityFactory
    : IJwtAssertionIdentityFactory
{
    private readonly ILoggerFactory _loggerFactory;
    private readonly ILogger<JwtAssertionIdentityFactory> _logger;
    private readonly HttpClient _http;

    /// <summary>Initializes a new instance of the <see cref="JwtAssertionIdentityFactory"/> class.</summary>
    /// <param name="loggerFactory">The logger factory for created services.</param>
    /// <param name="http">The HTTP client used to reach the token endpoint.</param>
    public JwtAssertionIdentityFactory(ILoggerFactory? loggerFactory, HttpClient http)
    {
        _loggerFactory = loggerFactory ?? NullLoggerFactory.Instance;
        _logger = _loggerFactory.CreateLogger<JwtAssertionIdentityFactory>();
        _http = http;
    }

    /// <inheritdoc />
    [ReturnsResultCodes(61000, 61002)]
    public Result<IIdentityService> Create(IIdentityServiceImplementationConfiguration configuration)
    {
        if (configuration is null)
            return Failure.From(IdentityLog<JwtAssertionIdentityFactory>.ConfigurationNotFound(_logger, "(null)"));

        if (configuration is not JwtAssertionConfiguration typed)
            return Failure.From(IdentityLog<JwtAssertionIdentityFactory>.TypedBodyMissing(_logger, configuration.GetType().Name, "JwtAssertion"));

        return Result<IIdentityService>.Succeeded(new JwtAssertionIdentityService(
                _loggerFactory.CreateLogger<JwtAssertionIdentityService>(),
                typed,
                new OAuth2TokenEndpointClient(_http, _loggerFactory.CreateLogger<OAuth2TokenEndpointClient>())));
    }

    /// <inheritdoc />
    [ReturnsResultCodes(61000, 61002)]
    public Result<IIdentityService> Create(IGenericConfiguration configuration)
        => configuration is IIdentityServiceImplementationConfiguration implementation
            ? Create(implementation)
            : Failure.From(IdentityLog<JwtAssertionIdentityFactory>.TypedBodyMissing(_logger, configuration?.GetType().Name ?? LogPlaceholders.Null, "JwtAssertion"));

    /// <inheritdoc />
    [ReturnsResultCodes(61000, 61002, 91002, 91010)]
    public Result<T> Create<T>(IGenericConfiguration configuration) where T : IGenericService
    {
        var result = Create(configuration);
        if (!result.HasSucceeded(out var resultValue))
            return result.PassUp<T>();

        return resultValue is T typed
            ? Result<T>.Succeeded(typed)
            : Failure.From(IdentityLog<JwtAssertionIdentityFactory>.ResultTypeMismatch(_logger, typeof(T).Name, nameof(JwtAssertionIdentityService)));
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
