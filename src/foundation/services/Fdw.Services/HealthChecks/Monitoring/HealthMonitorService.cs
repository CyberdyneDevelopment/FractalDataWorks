using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions.Health;
using Fdw.Services.Abstractions.Health.Monitoring;
using Fdw.Services.Abstractions.Health.Monitoring.Logging;

namespace Fdw.Services.HealthChecks.Monitoring;

/// <summary>
/// Default implementation of <see cref="IHealthMonitorService"/> that aggregates health
/// from registered <see cref="IHealthCheckable"/> services, tracks throughput via in-memory
/// circular buffers, and stores history with configurable retention.
/// </summary>
public sealed class HealthMonitorService : IHealthMonitorService
{
    private readonly IEnumerable<IHealthCheckable> _healthCheckables;
    private readonly IServiceProvider _serviceProvider;
    private readonly LocalHealthMonitorConfiguration _configuration;
    private readonly ILogger<HealthMonitorService> _logger;

    private readonly ConcurrentDictionary<string, CircularBuffer<HealthCheckPoint>> _historyBuffers = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, CircularBuffer<ThroughputDataPoint>> _throughputBuffers = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, DateTimeOffset> _serviceStartTimes = new(StringComparer.OrdinalIgnoreCase);

    private static readonly IHealthState HealthyState = HealthStates.ByName("Healthy");
    private static readonly IHealthState UnhealthyState = HealthStates.ByName("Unhealthy");

    /// <summary>
    /// Initializes a new instance of the <see cref="HealthMonitorService"/> class.
    /// </summary>
    /// <param name="healthCheckables">The registered health checkable services.</param>
    /// <param name="serviceProvider">The service provider for resolving dependencies.</param>
    /// <param name="configuration">The health monitor configuration.</param>
    /// <param name="logger">Optional logger instance.</param>
    public HealthMonitorService(
        IEnumerable<IHealthCheckable> healthCheckables,
        IServiceProvider serviceProvider,
        LocalHealthMonitorConfiguration configuration,
        ILogger<HealthMonitorService>? logger = null)
    {
        _healthCheckables = healthCheckables;
        _serviceProvider = serviceProvider;
        _configuration = configuration;
        _logger = logger ?? NullLogger<HealthMonitorService>.Instance;

        HealthMonitorLog<HealthMonitorService>.HealthMonitorInitialized(
            _logger,
            _configuration.CheckIntervalSeconds,
            _configuration.HistoryRetentionMinutes);
    }

    // ── IGenericService ─────────────────────────────────────────────────────────

    /// <inheritdoc/>
    public string Id => nameof(HealthMonitorService);

    /// <inheritdoc />
    public string Name => _configuration.Name;

    /// <inheritdoc/>
    public string ServiceType => "HealthMonitor";

    /// <inheritdoc/>
    public bool IsAvailable => true;

    /// <inheritdoc/>
    [ReturnsResultCodes(90004)]
    public Task<Result<T>> Execute<T>(IGenericCommand command, CancellationToken cancellationToken = default)
        => Task.FromResult<Result<T>>(Failure.From(HealthMonitorLog<HealthMonitorService>.CommandsNotSupported(_logger, Id)));

    /// <inheritdoc/>
    [ReturnsResultCodes(90004)]
    public Task<Result> Execute(IGenericCommand command, CancellationToken cancellationToken = default)
        => Task.FromResult<Result>(Failure.From(HealthMonitorLog<HealthMonitorService>.CommandsNotSupported(_logger, Id)));

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<SystemHealthSnapshot>> GetSystemHealth(CancellationToken cancellationToken = default)
    {
        var checkables = _healthCheckables.ToList();
        HealthMonitorLog<HealthMonitorService>.SystemHealthCheckStarting(_logger, checkables.Count);

        var serviceSnapshots = new List<ServiceHealthSnapshot>();
        IHealthState worstStatus = HealthyState;

        foreach (var checkable in checkables)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var checkedService = await CheckService(checkable, cancellationToken).ConfigureAwait(false);
            if (!checkedService.HasSucceeded(out var checkedServiceValue) || checkedServiceValue is not { } snapshot)
                return checkedService.PassUp<SystemHealthSnapshot>();

            serviceSnapshots.Add(snapshot);

            if (!snapshot.Status.IsHealthy && worstStatus.IsHealthy)
            {
                worstStatus = snapshot.Status;
            }
            else if (snapshot.Status.Id == UnhealthyState.Id)
            {
                worstStatus = snapshot.Status;
            }
        }

        var systemSnapshot = new SystemHealthSnapshot
        {
            OverallStatus = worstStatus,
            Services = serviceSnapshots,
            Timestamp = DateTimeOffset.UtcNow
        };

        if (worstStatus.IsHealthy)
            HealthMonitorLog<HealthMonitorService>.SystemHealthCheckCompleted(_logger, worstStatus.Name);
        else
            HealthMonitorLog<HealthMonitorService>.SystemHealthCheckUnhealthy(_logger, worstStatus.Name);

        return Result<SystemHealthSnapshot>.Succeeded(systemSnapshot);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<ServiceHealthSnapshot>> GetServiceHealth(string serviceName, CancellationToken cancellationToken = default)
    {
        HealthMonitorLog<HealthMonitorService>.ServiceHealthCheckStarting(_logger, serviceName);

        var checkable = _healthCheckables.FirstOrDefault(c =>
            string.Equals(c.ServiceName, serviceName, StringComparison.OrdinalIgnoreCase));

        if (checkable is null)
        {
            var message = HealthMonitorLog<HealthMonitorService>.ServiceNotFound(_logger, serviceName);
            return Failure.From(message);
        }

        return await CheckService(checkable, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(31000)]
    public Task<Result<ThroughputData>> GetThroughput(string serviceName, TimeSpan window, CancellationToken cancellationToken = default)
    {
        HealthMonitorLog<HealthMonitorService>.GettingThroughput(_logger, serviceName, window.TotalSeconds);

        var recorded = RecordedItems(_throughputBuffers, serviceName);
        if (recorded is null)
        {
            var message = HealthMonitorLog<HealthMonitorService>.ServiceNotFound(_logger, serviceName);
            return Task.FromResult<Result<ThroughputData>>(Failure.From(message));
        }

        var cutoff = DateTimeOffset.UtcNow - window;
        var dataPoints = recorded
            .Where(dp => dp.Timestamp >= cutoff)
            .OrderBy(dp => dp.Timestamp)
            .ToList();

        var totalRequests = dataPoints.Sum(dp => dp.RequestCount);
        var totalErrors = dataPoints.Sum(dp => dp.ErrorCount);
        var windowSeconds = window.TotalSeconds;

        double avgLatency = 0;
        double p95Latency = 0;

        if (dataPoints.Count > 0)
        {
            avgLatency = dataPoints.Average(dp => dp.AverageLatencyMs);
            var sorted = dataPoints.OrderBy(dp => dp.AverageLatencyMs).ToList();
            var p95Index = (int)Math.Ceiling(sorted.Count * 0.95) - 1;
            if (p95Index >= 0 && p95Index < sorted.Count)
            {
                p95Latency = sorted[p95Index].AverageLatencyMs;
            }
        }

        var throughput = new ThroughputData
        {
            ServiceName = serviceName,
            RequestsPerSecond = windowSeconds > 0 ? totalRequests / windowSeconds : 0,
            AvgLatencyMs = avgLatency,
            P95LatencyMs = p95Latency,
            ErrorRate = totalRequests > 0 ? (double)totalErrors / totalRequests : 0,
            DataPoints = dataPoints
        };

        HealthMonitorLog<HealthMonitorService>.ThroughputComputed(
            _logger,
            serviceName,
            throughput.RequestsPerSecond,
            throughput.AvgLatencyMs,
            dataPoints.Count);

        return Task.FromResult(Result<ThroughputData>.Succeeded(throughput));
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(31000)]
    public Task<Result<IReadOnlyList<HealthCheckPoint>>> GetHealthHistory(string serviceName, TimeSpan window, CancellationToken cancellationToken = default)
    {
        HealthMonitorLog<HealthMonitorService>.GettingHealthHistory(_logger, serviceName, window.TotalSeconds);

        var recorded = RecordedItems(_historyBuffers, serviceName);
        if (recorded is null)
        {
            var message = HealthMonitorLog<HealthMonitorService>.ServiceNotFound(_logger, serviceName);
            return Task.FromResult<Result<IReadOnlyList<HealthCheckPoint>>>(Failure.From(message));
        }

        var cutoff = DateTimeOffset.UtcNow - window;
        var history = recorded
            .Where(cp => cp.Timestamp >= cutoff)
            .OrderBy(cp => cp.Timestamp)
            .ToList();

        HealthMonitorLog<HealthMonitorService>.HealthHistoryReturned(_logger, history.Count, serviceName);

        return Task.FromResult(Result<IReadOnlyList<HealthCheckPoint>>.Succeeded(history));
    }

    // Why the registered services decide whether a service exists and the buffers only say what was recorded: a service
    // records into its buffers when a check runs, so a registered service that has not been checked yet has no buffer
    // and an empty history is the true answer for it. Only a name no registered service carries is not found (null).
    private List<T>? RecordedItems<T>(ConcurrentDictionary<string, CircularBuffer<T>> buffers, string serviceName)
    {
        if (buffers.TryGetValue(serviceName, out var buffer))
            return buffer.GetItems();

        return _healthCheckables.Any(c => string.Equals(c.ServiceName, serviceName, StringComparison.OrdinalIgnoreCase))
            ? new List<T>()
            : null;
    }

    // A failed check is an unhealthy service; a check that neither succeeded nor failed (a cancel) records nothing and passes up whole (FDW-6830).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<ServiceHealthSnapshot>> CheckService(IHealthCheckable checkable, CancellationToken cancellationToken)
    {
        var serviceName = checkable.ServiceName;
        HealthMonitorLog<HealthMonitorService>.ServiceHealthCheckStarting(_logger, serviceName);

        var stopwatch = Stopwatch.StartNew();
        IHealthState status;
        string? details = null;

        try
        {
            var result = await checkable.CheckHealth(_serviceProvider, cancellationToken).ConfigureAwait(false);
            stopwatch.Stop();

            if (result.IsCancelled)
                return result.PassUp<ServiceHealthSnapshot>();

            if (result.HasSucceeded(out var resultValue) && resultValue is not null)
            {
                status = resultValue.Status;
                details = resultValue.Description;
            }
            else
            {
                status = UnhealthyState;
                details = result.CurrentMessage;
                // Ended here: a check that failed is the answer that the service is unhealthy, and the snapshot carries its message.
                result.PassUp().LogAndEnd(_ => HealthMonitorLog<HealthMonitorService>.ServiceHealthCheckReturnedFailure(_logger, serviceName, details));
            }
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            // A check that throws is an unhealthy service: it is recorded as one, and the answer carries the exception's message (FDW-7542).
            return Result<ServiceHealthSnapshot>.Succeeded(Recorded(serviceName, UnhealthyState, ex.Message, stopwatch.Elapsed.TotalMilliseconds), HealthMonitorLog<HealthMonitorService>.ServiceHealthCheckFailed(_logger, ex, serviceName));
        }

        return Result<ServiceHealthSnapshot>.Succeeded(Recorded(serviceName, status, details, stopwatch.Elapsed.TotalMilliseconds));
    }

    // Logs how the check ended, adds it to the service's history and throughput buffers, and gives the snapshot of it.
    private ServiceHealthSnapshot Recorded(string serviceName, IHealthState status, string? details, double responseTimeMs)
    {
        if (status.IsHealthy)
            HealthMonitorLog<HealthMonitorService>.ServiceHealthCheckCompleted(_logger, serviceName, status.Name, responseTimeMs);
        else
            HealthMonitorLog<HealthMonitorService>.ServiceHealthCheckCompletedUnhealthy(_logger, serviceName, status.Name, responseTimeMs);

        var startTime = _serviceStartTimes.GetOrAdd(serviceName, DateTimeOffset.UtcNow);

        var checkpoint = new HealthCheckPoint
        {
            Timestamp = DateTimeOffset.UtcNow,
            Status = status,
            ResponseTimeMs = responseTimeMs,
            Details = details
        };

        var maxHistoryEntries = (_configuration.HistoryRetentionMinutes * 60) / Math.Max(_configuration.CheckIntervalSeconds, 1);
        var historyBuffer = _historyBuffers.GetOrAdd(serviceName, _ => new CircularBuffer<HealthCheckPoint>(Math.Max(maxHistoryEntries, 100)));
        historyBuffer.Add(checkpoint);

        var throughputBuffer = _throughputBuffers.GetOrAdd(serviceName, _ => new CircularBuffer<ThroughputDataPoint>(Math.Max(_configuration.ThroughputWindowSeconds, 100)));
        throughputBuffer.Add(new ThroughputDataPoint
        {
            Timestamp = DateTimeOffset.UtcNow,
            RequestCount = 1,
            AverageLatencyMs = responseTimeMs,
            ErrorCount = status.IsHealthy ? 0 : 1
        });

        return new ServiceHealthSnapshot
        {
            Name = serviceName,
            Status = status,
            ResponseTimeMs = responseTimeMs,
            LastCheckAt = DateTimeOffset.UtcNow,
            Uptime = DateTimeOffset.UtcNow - startTime
        };
    }
}
