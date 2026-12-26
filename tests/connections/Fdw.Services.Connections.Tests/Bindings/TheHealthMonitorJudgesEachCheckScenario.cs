using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Connections.Tests.Bindings;

/// <summary>
/// What one scenario of TheHealthMonitorJudgesEachCheck.feature (FDW-9498) holds: the connections the monitor checks at start, how each one's probe answers, whose
/// each one is, a health store and the evaluations of connection checks that keep what reached them, the copy's role, and the worker's log by event id.
/// </summary>
internal sealed class TheHealthMonitorJudgesEachCheckScenario
{
    /// <summary>The event id of ConnectionHealthMonitorWorkerLog.CheckNotJudged.</summary>
    public const int NotJudgedEvent = 12243;

    /// <summary>The event id of ConnectionHealthMonitorWorkerLog.CheckTenantNotRead.</summary>
    public const int TenantNotReadEvent = 12244;

    // So short that a test waits for the passes, never for the clock. It is the longest scan wait too (FDW-9668): no connection here states an interval, so after
    // the first scan none is due and the monitor waits its longest bound; with a longer one the third question to the role, which shows the first scan ended,
    // would come only after it.
    private static readonly TimeSpan ShortestScan = TimeSpan.FromMilliseconds(20);

    private readonly List<IConnectionImplementationConfiguration> _connections = [];
    private readonly Dictionary<Guid, IGenericConnection> _probing = [];
    private readonly Dictionary<Guid, IGenericMessage> _notBuilt = [];
    private readonly Dictionary<string, Guid> _ids = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Guid> _tenants = new(StringComparer.Ordinal);
    private readonly Mock<IConnectionHealthService> _health = new();
    private readonly Mock<IConnectionTenants> _owners = new();
    private readonly Mock<IEvaluations<ConnectionCheck>> _evaluations = new();
    private readonly RecordingLogger _logger = new();

    public TheHealthMonitorJudgesEachCheckScenario()
    {
        _health
            .Setup(h => h.RecordHealthCheck(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<int?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());
        _evaluations
            .Setup(e => e.Judge(It.IsAny<ConnectionCheck>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<EvaluationReport>.Success(new EvaluationReport(1, [], [])));
    }

    /// <summary>Gets every check the evaluations were asked to judge, in the order asked.</summary>
    public IReadOnlyList<ConnectionCheck> Judged =>
        [.. _evaluations.Invocations
            .Where(i => string.Equals(i.Method.Name, nameof(IEvaluations<ConnectionCheck>.Judge), StringComparison.Ordinal) && i.Arguments.Count == 2)
            .Select(i => (ConnectionCheck)i.Arguments[0])];

    /// <summary>The Id of a connection.</summary>
    /// <param name="name">Its name.</param>
    /// <returns>The Id.</returns>
    public Guid Id(string name) => _ids[name];

    /// <summary>The Id of a tenant a scenario states.</summary>
    /// <param name="alias">The tenant's name in the scenario.</param>
    /// <returns>The Id.</returns>
    public Guid Tenant(string alias) => _tenants[alias];

    /// <summary>How many checks of a connection the health store kept.</summary>
    /// <param name="name">The connection.</param>
    /// <returns>The count.</returns>
    public int Recorded(string name) => _health.Invocations.Count(i =>
        string.Equals(i.Method.Name, nameof(IConnectionHealthService.RecordHealthCheck), StringComparison.Ordinal)
        && string.Equals((string)i.Arguments[1], name, StringComparison.Ordinal));

    /// <summary>How many times the worker logged an event.</summary>
    /// <param name="eventId">The event id.</param>
    /// <returns>The count.</returns>
    public int Logged(int eventId) => _logger.CountOf(eventId);

    /// <summary>A connection checked at start, of a tenant, whose probe answers as stated.</summary>
    /// <param name="name">The connection's name.</param>
    /// <param name="tenant">The tenant's name in the scenario.</param>
    /// <param name="probe">The probe's answer: success, or the reason it did not connect.</param>
    public void Probed(string name, string tenant, IGenericResult probe)
    {
        var id = Connection(name, tenant);
        var probing = new Mock<IGenericConnection>();
        probing.As<ISupportsHealthProbe>().Setup(p => p.Probe(It.IsAny<CancellationToken>())).ReturnsAsync(probe);
        _probing[id] = probing.Object;
    }

    /// <summary>A connection checked at start, of a tenant, that cannot be built.</summary>
    /// <param name="name">The connection's name.</param>
    /// <param name="tenant">The tenant's name in the scenario.</param>
    /// <param name="reason">Why it cannot be built.</param>
    public void NotBuilt(string name, string tenant, IGenericMessage reason) => _notBuilt[Connection(name, tenant)] = reason;

    /// <summary>The tenant of a connection cannot be read.</summary>
    /// <param name="name">The connection.</param>
    public void TenantUnreadable(string name) =>
        _owners.Setup(o => o.TenantOf(_ids[name], It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<Guid>.Failure(new GenericMessage("the row of the connection could not be read in this scenario")));

    /// <summary>The evaluations refuse to judge the checks of a connection.</summary>
    /// <param name="name">The connection.</param>
    public void RefuseToJudge(string name) =>
        _evaluations.Setup(e => e.Judge(It.Is<ConnectionCheck>(c => string.Equals(c.Name, name, StringComparison.Ordinal)), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<EvaluationReport>.Failure(new GenericMessage("the evaluations could not be read in this scenario")));

    /// <summary>Runs the monitor until its role has been asked a third time, which is after the start and the first scan have ended.</summary>
    /// <param name="role">The copy's role.</param>
    /// <returns>A task.</returns>
    public async Task RunStartAndFirstScan(ScriptedSlotRole role)
    {
        var configurations = new Mock<IConnectionConfigurationProvider>();
        configurations
            .Setup(p => p.Get(ConfigurationLevels.RecordOnly, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<IConnectionImplementationConfiguration>>.Success([.. _connections]));
        var built = new Mock<IAdministeredConnectionProvider>();
        foreach (var (id, connection) in _probing)
        {
            built.Setup(p => p.Get(id, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IGenericConnection>.Success(connection));
        }

        foreach (var (id, reason) in _notBuilt)
        {
            built.Setup(p => p.Get(id, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IGenericConnection>.Failure(reason));
        }

        var services = new ServiceCollection();
        services.AddSingleton(configurations.Object);
        services.AddSingleton(built.Object);
        services.AddSingleton(_health.Object);
        services.AddSingleton(_owners.Object);
        services.AddSingleton(_evaluations.Object);
        services.AddSingleton<IAuthenticationContextAccessor, AuthenticationContextAccessor>();

        using var worker = new ConnectionHealthMonitorWorker(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), ShortestScan, ShortestScan, role, _logger);
        await worker.StartAsync(TestContext.Current.CancellationToken);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        while (role.Asked < 3)
        {
            await Task.Delay(10, timeout.Token);
        }

        await worker.StopAsync(TestContext.Current.CancellationToken);
    }

    // Checked at start and never on a scan: no interval is stated, so no scan finds it due, and each connection is checked once.
    private Guid Connection(string name, string tenant)
    {
        var id = Guid.NewGuid();
        _ids[name] = id;
        if (!_tenants.ContainsKey(tenant))
        {
            _tenants[tenant] = Guid.NewGuid();
        }

        var connection = new Mock<IConnectionImplementationConfiguration>();
        connection.SetupGet(c => c.Id).Returns(id);
        connection.SetupGet(c => c.Name).Returns(name);
        connection.SetupGet(c => c.HealthCheckEnabled).Returns(true);
        connection.SetupGet(c => c.HealthCheckOnStartup).Returns(true);
        connection.SetupGet(c => c.HealthCheckIntervalSeconds).Returns((int?)null);
        _connections.Add(connection.Object);
        _owners.Setup(o => o.TenantOf(id, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<Guid>.Success(_tenants[tenant]));
        return id;
    }

    private sealed class RecordingLogger : ILogger<ConnectionHealthMonitorWorker>
    {
        private readonly List<int> _events = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (_events)
            {
                _events.Add(eventId.Id);
            }
        }

        public int CountOf(int eventId)
        {
            lock (_events)
            {
                return _events.Count(e => e == eventId);
            }
        }
    }
}
