using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Connections.Tests.Bindings;

/// <summary>
/// What one scenario of AStandbyCopyProbesNoConnection.feature (FDW-8432) holds: one connection the monitor checks at start and on every
/// scan, a probe and a health store that count what reached them, the scripted role of the copy, and the worker's log by event id.
/// </summary>
internal sealed class AStandbyCopyProbesNoConnectionScenario
{
    // So short that a test waits for the passes, never for the clock; the role script, not time, decides which passes probe.
    private static readonly TimeSpan ShortestScan = TimeSpan.FromMilliseconds(20);

    private readonly Mock<IConnectionImplementationConfiguration> _connection = new();
    private readonly Mock<IConnectionHealthService> _health = new();
    private readonly RecordingLogger _logger = new();
    private int _probes;

    public ScriptedSlotRole? Role { get; set; }

    public int Probes => Volatile.Read(ref _probes);

    public int Recorded(string name) => _health.Invocations.Count(i =>
        string.Equals(i.Method.Name, nameof(IConnectionHealthService.RecordHealthCheck), StringComparison.Ordinal)
        && string.Equals((string)i.Arguments[1], name, StringComparison.Ordinal));

    public int RecordedAll => _health.Invocations.Count(i =>
        string.Equals(i.Method.Name, nameof(IConnectionHealthService.RecordHealthCheck), StringComparison.Ordinal));

    public int Logged(int eventId) => _logger.CountOf(eventId);

    public static Result<bool> Live() => Result<bool>.Succeeded(true);

    public static Result<bool> Standby() => Result<bool>.Succeeded(false);

    public static Result<bool> Unknown() =>
        Failure.From(SlotRoleLog<AStandbyCopyProbesNoConnectionScenario>.RoleFileUnreadable(NullLogger<AStandbyCopyProbesNoConnectionScenario>.Instance, "/var/lib/app-slots/test/role", "gone"));

    public void Connection(string name)
    {
        _connection.SetupGet(c => c.Id).Returns(Guid.NewGuid());
        _connection.SetupGet(c => c.Name).Returns(name);
        _connection.SetupGet(c => c.HealthCheckEnabled).Returns(true);
        _connection.SetupGet(c => c.HealthCheckOnStartup).Returns(true);
        // Due on every scan, so whether a scan probes is the role's answer alone.
        _connection.SetupGet(c => c.HealthCheckIntervalSeconds).Returns(0);
        _health
            .Setup(h => h.RecordHealthCheck(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<bool>(),
                It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());
    }

    /// <summary>Runs the monitor until its role has been asked a third time, which is after the start and the first scan have ended.</summary>
    public async Task RunStartAndFirstScan()
    {
        var role = Role ?? throw new InvalidOperationException("The scenario states the copy's role before the monitor runs.");
        var probing = new Mock<IGenericConnection>();
        probing.As<ISupportsHealthProbe>().Setup(p => p.Probe(It.IsAny<CancellationToken>())).Returns(() =>
        {
            Interlocked.Increment(ref _probes);
            return Task.FromResult(Result.Succeeded());
        });
        var configurations = new Mock<IConnectionConfigurationProvider>();
        configurations
            .Setup(p => p.Get(ConfigurationLevels.RecordOnly, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IConnectionImplementationConfiguration>>.Succeeded(new[] { _connection.Object }));
        var connections = new Mock<IAdministeredConnectionProvider>();
        connections
            .Setup(p => p.Get(_connection.Object.Id, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IGenericConnection>.Succeeded(probing.Object));
        var services = new ServiceCollection();
        services.AddSingleton(configurations.Object);
        services.AddSingleton(connections.Object);
        services.AddSingleton(_health.Object);
        services.AddSingleton<IAuthenticationContextAccessor, AuthenticationContextAccessor>();

        using var worker = new ConnectionHealthMonitorWorker(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), ShortestScan, TimeSpan.FromMinutes(1), role, _logger);
        await worker.StartAsync(TestContext.Current.CancellationToken);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        while (role.Asked < 3)
            await Task.Delay(10, timeout.Token);
        await worker.StopAsync(TestContext.Current.CancellationToken);
    }

    // The event ids of ConnectionHealthMonitorWorkerLog.PassSkippedStandby and PassSkippedRoleUnknown.
    public const int SkippedStandbyEvent = 12217;

    public const int SkippedUnknownEvent = 12218;

    private sealed class RecordingLogger : ILogger<ConnectionHealthMonitorWorker>
    {
        private readonly List<int> _events = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (_events) _events.Add(eventId.Id);
        }

        public int CountOf(int eventId)
        {
            lock (_events) return _events.Count(e => e == eventId);
        }
    }
}
