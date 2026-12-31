using Fdw.Services;
using System;
using System.Collections.Generic;
using Fdw.Abstractions;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions.Health;
using Fdw.Services.Abstractions.Health.Monitoring;
using Fdw.Services.Abstractions.Health.Monitoring.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.HealthChecks.Monitoring;

/// <summary>
/// Factory for the in-process <see cref="HealthMonitorService"/> — the "Local" option of the health
/// monitor domain, used by hosts that ARE the health source (e.g. the API host).
/// </summary>
/// <remarks>
/// Injects the registered <see cref="IHealthCheckable"/> services and the host
/// <see cref="IServiceProvider"/> — the latter because the <see cref="IHealthCheckable.CheckHealth"/>
/// contract itself takes an <see cref="IServiceProvider"/>; the factory passes it through, it never
/// service-locates its own dependencies.
/// </remarks>
public sealed class LocalHealthMonitorFactory
    : ServiceFactoryBase<IHealthMonitorService, LocalHealthMonitorConfiguration>, ILocalHealthMonitorFactory
{
    private readonly IEnumerable<IHealthCheckable> _healthCheckables;
    private readonly IServiceProvider _services;
    private readonly ILogger<LocalHealthMonitorFactory> _logger;
    private readonly ILoggerFactory? _loggerFactory;

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, Lazy<IHealthMonitorService>> _instances =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Initializes a new instance of the <see cref="LocalHealthMonitorFactory"/> class.
    /// </summary>
    public LocalHealthMonitorFactory(
        IEnumerable<IHealthCheckable> healthCheckables,
        IServiceProvider services,
        ILoggerFactory? loggerFactory = null)
    {
        _healthCheckables = healthCheckables;
        _services = services;
        _loggerFactory = loggerFactory;
        _logger = loggerFactory?.CreateLogger<LocalHealthMonitorFactory>()
            ?? NullLogger<LocalHealthMonitorFactory>.Instance;
    }

    /// <inheritdoc/>
    [ReturnsResultCodes]
    public override Result<IHealthMonitorService> Create(LocalHealthMonitorConfiguration configuration)
    {
        var instance = _instances.GetOrAdd(
            configuration.Name,
            _ => new Lazy<IHealthMonitorService>(() =>
                new HealthMonitorService(
                    _healthCheckables,
                    _services,
                    configuration,
                    _loggerFactory?.CreateLogger<HealthMonitorService>()))).Value;
        return Result<IHealthMonitorService>.Succeeded(instance);
    }



    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    Result<IGenericService> IServiceFactory.Create(IGenericConfiguration configuration)
    {
        var result = Create(configuration);
        // Why the null check (FDW-8212): a None of a type that can hold null answers HasSucceeded with null, and PassUp keeps it a None.
        return result.HasSucceeded(out var resultValue) && resultValue is not null
            ? Result<IGenericService>.Succeeded(resultValue)
            : result.PassUp<IGenericService>();
    }
}
