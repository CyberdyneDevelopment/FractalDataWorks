using System;
using System.Diagnostics.CodeAnalysis;
using System.Net.Http;
using Fdw.Abstractions;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions.Health.Monitoring;
using Fdw.Services.Abstractions.Health.Monitoring.Logging;
using Fdw.Services.HealthChecks.Monitoring;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Conventions;

namespace Fdw.Web.Analytics.Clients;

/// <summary>
/// Factory for <see cref="HttpHealthMonitorService"/> — the "HttpClient" option of the health
/// monitor domain.
/// </summary>
public sealed class HttpHealthMonitorFactory : IHttpHealthMonitorFactory
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<HttpHealthMonitorFactory> _logger;
    private readonly ILoggerFactory? _loggerFactory;

    /// <summary>Initializes a new instance of the <see cref="HttpHealthMonitorFactory"/> class.</summary>
    public HttpHealthMonitorFactory(IHttpClientFactory httpClientFactory, ILoggerFactory? loggerFactory = null)
    {
        _httpClientFactory = httpClientFactory;
        _loggerFactory = loggerFactory;
        _logger = loggerFactory?.CreateLogger<HttpHealthMonitorFactory>()
            ?? NullLogger<HttpHealthMonitorFactory>.Instance;
    }

    /// <inheritdoc/>
    [ReturnsResultCodes]
    public Result<IHealthMonitorService> Create(IHealthMonitorImplementationConfiguration configuration)
    {
        return Result<IHealthMonitorService>.Succeeded(new HttpHealthMonitorService(
                _httpClientFactory,
                _loggerFactory?.CreateLogger<HttpHealthMonitorService>()));
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(41002)]
    public Result<IHealthMonitorService> Create(IGenericConfiguration configuration)
    {
        // The implementation, for the same reason as the Local factory: the provider hands over what
        // the domain row named. This service takes nothing from it, but the cast still has to match
        // what arrives or it refuses every configuration.
        if (configuration is not IHealthMonitorImplementationConfiguration)
        {
            return Failure.From(HealthMonitorLog<HttpHealthMonitorFactory>.FactoryConfigurationCastFailed(
                    _logger, nameof(HttpHealthMonitorFactory),
                    nameof(IHealthMonitorImplementationConfiguration), configuration?.GetType().Name ?? LogPlaceholders.NullName));
        }

        return Result<IHealthMonitorService>.Succeeded(new HttpHealthMonitorService(
                _httpClientFactory,
                _loggerFactory?.CreateLogger<HttpHealthMonitorService>()));
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(41002, 91010)]
    public Result<T> Create<T>(IGenericConfiguration configuration) where T : IGenericService
    {
        var result = Create(configuration);
        if (!result.HasSucceeded(out var resultValue))
            return result.PassUp<T>();
        return resultValue is T typed
            ? Result<T>.Succeeded(typed)
            : Failure.From(HealthMonitorLog<HttpHealthMonitorFactory>.FactoryConfigurationCastFailed(
                    _logger, nameof(HttpHealthMonitorFactory), typeof(T).Name, resultValue!.GetType().Name));
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(41002, 91010)]
    Result<IGenericService> IServiceFactory.Create(IGenericConfiguration configuration)
    {
        var result = Create(configuration);
        // Why the null check (FDW-8212): a None of a type that can hold null answers HasSucceeded with null, and PassUp keeps it a None.
        return result.HasSucceeded(out var resultValue) && resultValue is not null
            ? Result<IGenericService>.Succeeded(resultValue)
            : result.PassUp<IGenericService>();
    }
}
