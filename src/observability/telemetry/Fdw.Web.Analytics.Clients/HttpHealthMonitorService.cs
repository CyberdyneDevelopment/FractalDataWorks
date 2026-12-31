using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions.Health.Monitoring;
using Fdw.Services.Abstractions.Health.Monitoring.Logging;
using Fdw.Web.Analytics.Clients.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Web.Analytics.Clients;

/// <summary>
/// HTTP-backed implementation of <see cref="IHealthMonitorService"/> for use in the UI.
/// Delegates to the health API endpoints instead of running health checks directly.
/// </summary>
public sealed class HttpHealthMonitorService : IHealthMonitorService
{
    /// <summary>The detail key that carries the HTTP status the remote monitor answered with, beside a failure's coded message.</summary>
    public const string UpstreamStatusDetailKey = "upstreamStatus";

    /// <summary>Gets the service category this instance belongs to.</summary>
    public string ServiceType => "HealthMonitor";

    private readonly HttpClient _httpClient;
    private readonly ILogger<HttpHealthMonitorService> _logger;

    /// <summary>Initializes a new instance of <see cref="HttpHealthMonitorService"/>.</summary>
    public HttpHealthMonitorService(IHttpClientFactory httpClientFactory, ILogger<HttpHealthMonitorService>? logger = null)
    {
        _httpClient = httpClientFactory.CreateClient("HealthMonitorClient");
        _logger = logger ?? NullLogger<HttpHealthMonitorService>.Instance;
    }

    // ── IGenericService ─────────────────────────────────────────────────────────

    /// <inheritdoc/>
    public string Id => nameof(HttpHealthMonitorService);

    /// <inheritdoc />
    public string Name => nameof(HttpHealthMonitorService);

    /// <inheritdoc/>
    public bool IsAvailable => true;

    /// <inheritdoc/>
    [ReturnsResultCodes(90004)]
    public Task<Result<T>> Execute<T>(Fdw.Abstractions.IGenericCommand command, CancellationToken cancellationToken = default)
        => Task.FromResult<Result<T>>(Failure.From(Fdw.Services.Abstractions.Health.Monitoring.Logging.HealthMonitorLog<HttpHealthMonitorService>.CommandsNotSupported(_logger, Id)));

    /// <inheritdoc/>
    [ReturnsResultCodes(90004)]
    public Task<Result> Execute(Fdw.Abstractions.IGenericCommand command, CancellationToken cancellationToken = default)
        => Task.FromResult<Result>(Failure.From(Fdw.Services.Abstractions.Health.Monitoring.Logging.HealthMonitorLog<HttpHealthMonitorService>.CommandsNotSupported(_logger, Id)));

    /// <inheritdoc />
    [ReturnsResultCodes(71000)]
    public async Task<Result<SystemHealthSnapshot>> GetSystemHealth(CancellationToken cancellationToken = default)
    {
        var response = await _httpClient.GetAsync("health/system", cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
            return Failure.From(HealthMonitorClientLog<HttpHealthMonitorService>.GetSystemHealthFailed(_logger, (int)response.StatusCode));

        // A body of null is the service saying it has none: a None, never a success forced over nothing (FDW-8862).
        var snapshot = await response.Content.ReadFromJsonAsync<SystemHealthSnapshot>(cancellationToken).ConfigureAwait(false);
        return snapshot is null ? Result<SystemHealthSnapshot>.NoValue() : Result<SystemHealthSnapshot>.Succeeded(snapshot);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<ServiceHealthSnapshot>> GetServiceHealth(string serviceName, CancellationToken cancellationToken = default)
    {
        var response = await _httpClient.GetAsync($"health/services/{Uri.EscapeDataString(serviceName)}", cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
            return ServiceFailure<ServiceHealthSnapshot>(response.StatusCode, serviceName, () => HealthMonitorClientLog<HttpHealthMonitorService>.GetServiceHealthFailed(_logger, serviceName, (int)response.StatusCode));

        var snapshot = await response.Content.ReadFromJsonAsync<ServiceHealthSnapshot>(cancellationToken).ConfigureAwait(false);
        return snapshot is null ? Result<ServiceHealthSnapshot>.NoValue() : Result<ServiceHealthSnapshot>.Succeeded(snapshot);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<ThroughputData>> GetThroughput(string serviceName, TimeSpan window, CancellationToken cancellationToken = default)
    {
        var windowStr = FormatWindow(window);
        var response = await _httpClient.GetAsync($"health/services/{Uri.EscapeDataString(serviceName)}/throughput?window={windowStr}", cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
            return ServiceFailure<ThroughputData>(response.StatusCode, serviceName, () => HealthMonitorClientLog<HttpHealthMonitorService>.GetThroughputFailed(_logger, serviceName, (int)response.StatusCode));

        var data = await response.Content.ReadFromJsonAsync<ThroughputData>(cancellationToken).ConfigureAwait(false);
        return data is null ? Result<ThroughputData>.NoValue() : Result<ThroughputData>.Succeeded(data);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<HealthCheckPoint>>> GetHealthHistory(string serviceName, TimeSpan window, CancellationToken cancellationToken = default)
    {
        var windowStr = FormatWindow(window);
        var response = await _httpClient.GetAsync($"health/services/{Uri.EscapeDataString(serviceName)}/history?window={windowStr}", cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
            return ServiceFailure<IReadOnlyList<HealthCheckPoint>>(response.StatusCode, serviceName, () => HealthMonitorClientLog<HttpHealthMonitorService>.GetHealthHistoryFailed(_logger, serviceName, (int)response.StatusCode));

        var history = await response.Content.ReadFromJsonAsync<List<HealthCheckPoint>>(cancellationToken).ConfigureAwait(false);
        return Result<IReadOnlyList<HealthCheckPoint>>.Succeeded(history ?? []);
    }

    // A remote that answers 404 for a service does not know it, which is the failure the local monitor answers for the same service
    // (HealthMonitorLog.ServiceNotFound, event 31000), so the service routes keep answering 404 for it whichever monitor this host uses.
    // Any other status is a failure of the call, never a not found: its own coded message names it, and the status travels as a detail
    // as well as in the message's text (FDW-6466).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<T> ServiceFailure<T>(HttpStatusCode status, string serviceName, Func<IGenericMessage> failedCall)
        => status == HttpStatusCode.NotFound
            ? Failure.From(HealthMonitorLog<HttpHealthMonitorService>.ServiceNotFound(_logger, serviceName))
            : Failure.From(failedCall()).WithDetails(ResultDetails.Create(UpstreamStatusDetailKey, (int)status));

    private static string FormatWindow(TimeSpan window)
    {
        if (window.TotalDays >= 1 && window.TotalDays == Math.Floor(window.TotalDays))
            return $"{(int)window.TotalDays}d";
        if (window.TotalHours >= 1 && window.TotalHours == Math.Floor(window.TotalHours))
            return $"{(int)window.TotalHours}h";
        return $"{(int)window.TotalMinutes}m";
    }
}
