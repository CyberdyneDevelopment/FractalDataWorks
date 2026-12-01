using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Tests.Execution;
using Fdw.Services.Hosts.Abstractions;
using Fdw.Services.Hosts.Configuration;
using Fdw.Services.Pipelines;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// What one scenario of ACopyTakesUpOnlyItsOwnSlotsRuns.feature (FDW-8432) holds: the real run request store over a gateway that answers one stored run and
/// that run's metrics row, and counts every write; the copy's slot; and the store's log by event id.
/// </summary>
internal sealed class OwnSlotRecoveryScenario
{
    // The event ids of PipelineRunRecoveryLog.RunOfAnotherSlotLeft and RunWithoutSlotLeft.
    public const int OtherSlotEvent = 22724;

    public const int NoSlotEvent = 22725;

    private const string HostName = "reference-etl";

    private static readonly Guid ThisHost = Guid.Parse("dddddddd-0000-0000-0000-000000000001");
    private static readonly Guid Tenant = Guid.Parse("cccccccc-0000-0000-0000-000000000003");

    private readonly Mock<IDataGateway> _gateway = new();
    private readonly Mock<IExecutionTracker> _tracker = new();
    private readonly RecordingLogger _logger = new();
    private int _writes;

    public string? Slot { get; set; }

    public bool SlotStated { get; set; }

    public PipelineRunRecovery? Recovered { get; private set; }

    public int Writes => Volatile.Read(ref _writes);

    public int Logged(int eventId) => _logger.CountOf(eventId);

    /// <summary>Stores one run of <paramref name="pipeline"/> for this host, its record in <paramref name="state"/>, its metrics row stating <paramref name="acceptedSlot"/>.</summary>
    public void StoredRun(string pipeline, IExecutionStateType state, string? acceptedSlot)
    {
        var request = new PipelineExecutionRequest
        {
            ExecutionId = Guid.NewGuid(), PipelineId = Guid.NewGuid(), PipelineName = pipeline, TriggerSource = "Schedule", TenantId = Tenant, RunRoles = ["DataWriter"],
        };
        var row = new EtlPipelineRunRequestRecord
        {
            ExecutionId = request.ExecutionId, TenantId = Tenant, Request = PipelineRunRequestJson.Write(request, NullLogger.Instance).Value!, HostId = ThisHost,
        };
        _gateway.Setup(g => g.Execute<IEnumerable<EtlPipelineRunRequestRecord>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<EtlPipelineRunRequestRecord>>.Success([row]));
        _gateway.Setup(g => g.Execute<IEnumerable<EtlPipelineRunRequestKey>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<EtlPipelineRunRequestKey>>.Success([new EtlPipelineRunRequestKey { ExecutionId = row.ExecutionId, HostId = ThisHost }]));
        _gateway.Setup(g => g.Execute<IEnumerable<EtlPipelineExecutionRecord>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<EtlPipelineExecutionRecord>>.Success(
                [new EtlPipelineExecutionRecord { Id = row.ExecutionId, PipelineName = pipeline, TenantId = Tenant, Status = state.Name, ExecutingSlot = acceptedSlot }]));
        _gateway.Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                Interlocked.Increment(ref _writes);
                return Task.FromResult<IGenericResult<int>>(GenericResult<int>.Success(1));
            });
        var item = new Mock<IExecutionItem>();
        item.SetupGet(i => i.Id).Returns(row.ExecutionId);
        item.SetupGet(i => i.State).Returns(state);
        item.SetupGet(i => i.CreatedAt).Returns(DateTimeOffset.UtcNow.AddMinutes(-5));
        _tracker.Setup(t => t.GetItem(row.ExecutionId, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IExecutionItem>.Success(item.Object));
        _tracker.Setup(t => t.ListExecutions(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<IExecutionItemType?>(), It.IsAny<IExecutionStateType?>(), It.IsAny<string?>(),
                It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IPagedResponse<IExecutionItem>>.Success(new PagedResponse<IExecutionItem>([], 1, 100, 0)));
    }

    /// <summary>Recovers the stored runs as the host's start does, with the operational connection the store reads set for the scenario alone.</summary>
    public async Task Recover()
    {
        if (!SlotStated)
            throw new InvalidOperationException("The scenario states the copy's slot first.");
        var gateways = new Mock<IDataGatewayProvider>();
        gateways.Setup(provider => provider.ByName("Main")).Returns(_gateway.Object);
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupProperty(a => a.Current);
        var environment = new Mock<IHostEnvironment>();
        environment.SetupGet(e => e.ApplicationName).Returns(HostName);
        var hosts = new Mock<IHostConfigurationProvider>();
        hosts.Setup(h => h.Get(HostName, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IHostImplementationConfiguration>.Success(new HostImplementationConfiguration { Id = ThisHost, Name = HostName }));
        var services = new ServiceCollection().AddSingleton(gateways.Object).AddSingleton(_tracker.Object).AddSingleton(accessor.Object)
            .AddSingleton(environment.Object).AddSingleton(hosts.Object).AddSingleton<IPipelineRunOrigins>(TestRunOrigins.Create(HostName, Slot))
            .AddSingleton(TestRunOrigins.Role(Slot)).BuildServiceProvider();
        var store = new PipelineRunRequestStore(services.GetRequiredService<IServiceScopeFactory>(), _logger);

        // The operational connection is one static that many test classes set; the feature is tagged nonparallelizable, and the value is given back.
        var before = PipelineTypes.OperationalConnection;
        PipelineTypes.OperationalConnection = "Ops";
        try
        {
            var recovered = await store.Recover(TestContext.Current.CancellationToken);
            recovered.IsSuccess.ShouldBeTrue(string.Concat(recovered.CurrentMessage));
            Recovered = recovered.Value;
        }
        finally
        {
            PipelineTypes.OperationalConnection = before;
        }
    }

    public IReadOnlyList<string> TakenUp => Recovered is not { } recovery
        ? throw new InvalidOperationException("The copy has not recovered its stored runs.")
        : [.. recovery.Requests.Select(r => r.PipelineName), .. recovery.Approvals.Select(r => r.PipelineName), .. recovery.Interrupted.Select(r => r.Request.PipelineName)];

    private sealed class RecordingLogger : ILogger<PipelineRunRequestStore>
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
