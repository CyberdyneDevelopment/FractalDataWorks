using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization.Abstractions;
using Fdw.Services.Buffering;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Limits;
using Fdw.Services.Data.Transformations;
using Fdw.Services.Descriptions;
using Fdw.Services.Etl.Abstractions.Evaluations;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Execution.AtOnceRecovery;
using Fdw.Services.Hosts.Abstractions;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Notifications;
using Fdw.Services.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Data.MsSql.Tests.RealMsSql;

/// <summary>One ETL host over the scratch database, with its own connections and memory (FDW-10331).</summary>
internal sealed class PipelineRunHostRig
{
    public const int TakeoverSeconds = 300;

    private const string HostName = "reference-etl";

    private readonly ServiceProvider _services;
    private readonly ConcurrentDictionary<Guid, PipelineRunHandle> _held = new();

    private PipelineRunHostRig(ServiceProvider services, SqlServerConfigurationGateway gateway)
    {
        _services = services;
        Gateway = gateway;
    }

    public SqlServerConfigurationGateway Gateway { get; }

    private IPipelineRunAcceptance Acceptance => _services.GetRequiredService<IPipelineRunAcceptance>();

    private CancellationTokenSource Stopping => _services.GetRequiredService<CancellationTokenSource>();

    private PipelineRunControl Control => _services.GetRequiredService<PipelineRunControl>();

    private IAuthenticationContextAccessor Accessor => _services.GetRequiredService<IAuthenticationContextAccessor>();

    public IExecutionTracker Tracker => _services.GetRequiredService<IExecutionTracker>();

    public PipelineExecutionQueue Queue => _services.GetRequiredService<PipelineExecutionQueue>();

    /// <summary>Makes a host.</summary>
    /// <param name="database">The scratch database.</param>
    /// <param name="hostId">The Id of the host's row.</param>
    /// <param name="slot">The slot.</param>
    /// <param name="isStoreDeclared">Whether the host only declares the operational store.</param>
    /// <param name="childStopWait">The seconds a stopped run waits for the runs it started; 0 for not set.</param>
    /// <param name="pipelineRead">What every read of a pipeline answers, or null for a stored pipeline.</param>
    /// <returns>The host.</returns>
    public static async Task<PipelineRunHostRig> Create(
        PipelineRunDatabaseFixture database, Guid hostId, string? slot = null, bool isStoreDeclared = false, int childStopWait = 300,
        Result<IPipelineImplementationConfiguration>? pipelineRead = null)
    {
        var gateway = new SqlServerConfigurationGateway(await database.Store(), database.Open) { KeepsSingleStatements = true };
        var accessor = new AuthenticationContextAccessor();
        var gateways = isStoreDeclared ? OverADeclaredStore(gateway, accessor) : OverAStoredConnection(gateway);
        var runs = new Mock<IHostPipelineRuns>();
        runs.SetupGet(r => r.HostName).Returns(HostName);
        runs.SetupGet(r => r.OperationalConnection).Returns(PipelineRunDatabaseFixture.StoreName);
        runs.SetupGet(r => r.HostsAtOnceRuns).Returns(true);
        runs.SetupGet(r => r.HostsQueuedRuns).Returns(true);
        var role = new Mock<ISlotRole>();
        role.SetupGet(r => r.SlotName).Returns(slot);
        role.Setup(r => r.BackgroundWorkMayRun()).Returns(Result<bool>.Succeeded(true));
        var requests = new Mock<IPipelineRunRequestStore>();
        var environment = Environment();
        var hosts = Hosts(hostId);
        var tracker = new ExecutionTrackingService(gateways, NullLoggerFactory.Instance, accessor, Scopes(accessor), PipelineRunDatabaseFixture.StoreName, eventAttempts: 3);
        var inHand = new PipelineRunsInHand();
        var queue = new PipelineExecutionQueue(requests.Object, Stops(), inHand);
        var settings = Settings(childStopWait);
        var origins = new PipelineRunOrigins(environment, role.Object);

        var services = new ServiceCollection()
            .AddSingleton(gateways).AddSingleton<IAuthenticationContextAccessor>(accessor).AddSingleton(runs.Object).AddSingleton(role.Object).AddSingleton(environment).AddSingleton(hosts)
            .AddSingleton<IExecutionTracker>(tracker).AddSingleton<IExecutionItemTransactions>(tracker).AddSingleton<IPipelineRunOrigins>(origins).AddSingleton(inHand).AddSingleton(queue).AddSingleton(settings).AddSingleton(requests.Object)
            .AddSingleton<IPipelineRunAcceptance>(new PipelineRunAcceptance(
                tracker, tracker, gateways, runs.Object, hosts, accessor, environment, origins, role.Object, settings, inHand,
                TimeProvider.System))
            .AddSingleton(new CancellationTokenSource()).AddSingleton(new PipelineRunControl()).AddSingleton(new PipelineRunPipelines()).AddSingleton(provider => provider.GetRequiredService<PipelineRunPipelines>().Provider())
            .AddSingleton(PipelineRunPipelines.Configurations(pipelineRead)).AddSingleton(PipelineRunPipelines.Grants()).AddSingleton(PipelineRunPipelines.Closures()).AddSingleton(Mock.Of<IPipelineStatusBroadcaster>())
            .AddSingleton<IPipelineRunRecords>(new PipelineRunRecords(tracker, gateways, runs.Object)).AddSingleton<IPipelineFailureReports>(new NoFailureReports()).AddScoped<BufferedRunWriters>()
            .AddSingleton(provider => new PipelineAtOnceRecovery(new PipelineHalfDoneRunRecords(provider.GetRequiredService<IServiceScopeFactory>(), runs.Object), new EndedHalfDoneRuns()))
            .BuildServiceProvider();
        var opened = await queue.Open(services.GetRequiredService<IServiceScopeFactory>(), TestContext.Current.CancellationToken);
        opened.IsSuccess.ShouldBeTrue(opened.CurrentMessage);
        return new PipelineRunHostRig(services, gateway);
    }

    /// <summary>The caller a scheduled fire is accepted as: the fire's tenant, with no role.</summary>
    /// <param name="tenant">The tenant.</param>
    /// <returns>The caller.</returns>
    public static TenantRunAuthenticationContext FireOf(Guid tenant) => new(tenant, "relayed-tenant-lookup", tenant, [], []);

    /// <summary>Looks for the fire's earlier run and accepts a new one when there is none, as the trigger does.</summary>
    /// <param name="key">The key of the fire.</param>
    /// <returns>The run and whether this call stored it.</returns>
    public async Task<Result<(Guid Run, bool IsNew)>> Fire(PipelineFireKey key)
    {
        Accessor.Current = FireOf(key.TenantId);
        var earlier = await Acceptance.EarlierRun(key, TestContext.Current.CancellationToken);
        if (!earlier.HasSucceeded(out var stored))
            return earlier.PassUp<(Guid, bool)>();

        return stored is { } run ? Result<(Guid, bool)>.Succeeded((run, false)) : await Accept(key);
    }

    /// <summary>Accepts a run of the fire.</summary>
    /// <param name="key">The key of the fire.</param>
    /// <param name="runMode">The run mode.</param>
    /// <returns>The run and whether this call stored it.</returns>
    public Task<Result<(Guid Run, bool IsNew)>> Accept(PipelineFireKey key, string runMode = "Queued") => AcceptAs(FireOf(key.TenantId), key, runMode);

    /// <summary>Accepts a run of the fire for a caller.</summary>
    /// <param name="caller">The caller, or null for none.</param>
    /// <param name="key">The key of the fire.</param>
    /// <param name="runMode">The run mode.</param>
    /// <returns>The run and whether this call stored it.</returns>
    public async Task<Result<(Guid Run, bool IsNew)>> AcceptAs(IAuthenticationContext? caller, PipelineFireKey key, string runMode = "Queued")
    {
        Accessor.Current = caller;
        var pipeline = Guid.NewGuid();
        var request = new PipelineExecutionRequest
        {
            ExecutionId = Guid.CreateVersion7(), PipelineId = pipeline, PipelineName = "nightly-load", TriggerSource = "Schedule", TenantId = key.TenantId, RunRoles = ["DataWriter"],
            Content = PipelineRunPipelines.Content(pipeline),
        };
        var accepted = await Acceptance.Accept(
            new PipelineRunToAccept { Request = request, RunMode = runMode, ItemName = "nightly-load", Facts = new Dictionary<string, object?>(StringComparer.Ordinal), Key = key },
            TestContext.Current.CancellationToken);
        if (!accepted.HasSucceeded(out var acceptedValue))
            return accepted.PassUp<(Guid, bool)>();

        using var run = acceptedValue.ShouldNotBeNull();
        return Result<(Guid, bool)>.Succeeded((run.ExecutionId, run.Request is not null));
    }

    /// <summary>Takes back a run that could not be started, as the trigger does.</summary>
    /// <param name="run">The run.</param>
    /// <param name="tenant">The tenant.</param>
    /// <returns>Whether the run was taken back.</returns>
    public async Task<Result> TakeBack(Guid run, Guid tenant)
    {
        Accessor.Current = FireOf(tenant);
        return await Acceptance.Refuse(run, "QueueFull", "The queue is full", TestContext.Current.CancellationToken);
    }

    /// <summary>Accepts a run another run started, as that run.</summary>
    /// <param name="parent">The run that started it.</param>
    /// <param name="tenant">The tenant.</param>
    /// <param name="triggerSource">What started the run.</param>
    /// <returns>The run.</returns>
    public async Task<Result<Guid>> AcceptUnder(Guid parent, Guid tenant, string triggerSource = "Step:report")
    {
        Accessor.Current = new TenantRunAuthenticationContext(Guid.NewGuid(), "nightly-load", tenant, ["DataWriter"], []);
        var pipeline = Guid.NewGuid();
        var accepted = await Acceptance.Accept(
            new PipelineRunToAccept
            {
                Request = new PipelineExecutionRequest
                {
                    ExecutionId = Guid.CreateVersion7(), PipelineId = pipeline, PipelineName = "daily-report", TriggerSource = triggerSource, TenantId = tenant,
                    RunRoles = ["DataWriter"], Content = PipelineRunPipelines.Content(pipeline),
                },
                RunMode = "Queued", ItemName = "daily-report", Facts = new Dictionary<string, object?>(StringComparer.Ordinal), ParentExecutionId = parent, StaysOnThisCopy = true,
            },
            TestContext.Current.CancellationToken);
        if (!accepted.HasSucceeded(out var acceptedValue))
            return accepted.PassUp<Guid>();

        using var run = acceptedValue.ShouldNotBeNull();
        return Result<Guid>.Succeeded(run.ExecutionId);
    }

    /// <summary>Runs an accepted run through the request processor, as the host does.</summary>
    /// <param name="run">The run.</param>
    /// <param name="tenant">The tenant.</param>
    /// <param name="work">The work of the run.</param>
    /// <param name="changedSinceStart">Whether the pipeline changed after the run was started.</param>
    /// <returns>A task that completes when the run is over.</returns>
    public Task Run(Guid run, Guid tenant, PipelineRunWork work, bool changedSinceStart = false)
    {
        var pipeline = _services.GetRequiredService<PipelineRunPipelines>().Add(run, work);
        var request = new PipelineExecutionRequest
        {
            ExecutionId = run, PipelineId = pipeline, PipelineName = "nightly-load", TriggerSource = "Schedule", TenantId = tenant,
            RunRoles = ["DataWriter"], Content = changedSinceStart ? PipelineRunPipelines.ContentBeforeAChange(pipeline) : PipelineRunPipelines.Content(pipeline), TimeoutSeconds = 3600,
        }.AsStored("Queued", true);
        var scopes = _services.GetRequiredService<IServiceScopeFactory>();
        var runs = _services.GetRequiredService<IHostPipelineRuns>();
        var processor = new PipelineRequestProcessor(new PipelineRunRequestStore(scopes, runs), scopes, runs, NullLogger<PipelineRequestProcessor>.Instance);
        var handle = Control.Register(run, Stopping.Token);
        _held[run] = handle;
        return Task.Run(
            async () =>
            {
                Accessor.Current = null;
                using (handle)
                    await processor.ProcessRequest(request, null, handle, Stopping.Token);
            },
            TestContext.Current.CancellationToken);
    }

    /// <summary>Waits for a task of a run; a timeout has the report of the run.</summary>
    /// <param name="run">The run's task, or null when it is not started.</param>
    /// <param name="awaited">The task to wait for.</param>
    /// <returns>A task that completes with the awaited one.</returns>
    public async Task InTime(Task? run, Task awaited)
    {
        try
        {
            await awaited;
        }
        catch (TimeoutException exception)
        {
            throw new TimeoutException($"{exception.Message} {Report(run)}", exception);
        }
    }

    /// <summary>The state of a run's task, the SQL errors and the longest calls to SQL Server.</summary>
    /// <param name="run">The run's task, or null when it is not started.</param>
    /// <returns>The report.</returns>
    public string Report(Task? run)
        => $"The run's task is {(run is null ? "not started" : run.Status.ToString())}. SQL errors: [{string.Join(", ", Gateway.Errors)}]. The host made {Gateway.Calls}.";

    /// <summary>Cancels a run this host is running.</summary>
    /// <param name="run">The run.</param>
    public void Cancel(Guid run) => Control.Cancel(run).IsSuccess.ShouldBeTrue();

    /// <summary>Ends the time of a run this host is running.</summary>
    /// <param name="run">The run.</param>
    public void TimeOut(Guid run) => _held[run].TimeOut();

    /// <summary>Stops a run this host is running, as an evaluation does.</summary>
    /// <param name="run">The run.</param>
    /// <param name="reason">The reason.</param>
    public void StopForEvaluation(Guid run, string reason) => Control.StopForEvaluation(run, reason).IsSuccess.ShouldBeTrue();

    /// <summary>Cancels a run this host is running, as the cancel endpoint does.</summary>
    /// <param name="run">The run.</param>
    /// <param name="tenant">The tenant.</param>
    /// <returns>A task that completes when the cancel is accepted.</returns>
    public async Task CancelThroughTheApi(Guid run, Guid tenant)
    {
        Accessor.Current = new SystemAuthenticationContext(tenant);
        Cancel(run);
        var moved = await _services.GetRequiredService<IExecutionTracker>()
            .TransitionState(run, ExecutionStateTypes.Cancelled, actor: "a person", cancellationToken: TestContext.Current.CancellationToken);
        moved.IsSuccess.ShouldBeTrue(moved.CurrentMessage);
    }

    /// <summary>Makes the reader of a pipeline's finished runs.</summary>
    /// <returns>The reader.</returns>
    public IPipelineRunHistory History()
        => new PipelineRunHistory(_services.GetRequiredService<IDataGatewayProvider>(), _services.GetRequiredService<IExecutionTracker>(), _services.GetRequiredService<IHostPipelineRuns>());

    /// <summary>Makes the record of the pipelines the failure rule disabled.</summary>
    /// <returns>The record.</returns>
    public IPipelineDisableRecord DisableRecord() => new PipelineDisableRecord(_services.GetRequiredService<IExecutionTracker>());

    /// <summary>Acts as a tenant's system caller.</summary>
    /// <param name="tenant">The tenant.</param>
    public void ActAsSystemOf(Guid tenant) => Accessor.Current = new SystemAuthenticationContext(tenant);

    /// <summary>Stops the host.</summary>
    public void StopHost() => Stopping.Cancel();

    /// <summary>Starts the stored runs nobody has in hand.</summary>
    /// <param name="liveFor">How long the host has been live.</param>
    /// <returns>A task that completes with the pass.</returns>
    public Task StartStoredRuns(TimeSpan liveFor) => new PipelineStoredRunStarter(
        _services.GetRequiredService<IServiceScopeFactory>(), _services.GetRequiredService<IHostPipelineRuns>(), Queue, new PipelineRunHolds(),
        _services.GetRequiredService<IPipelineRunRequestStore>(), new PipelineAtOnceRecovery(new NoHalfDoneRuns(), new NoHalfDoneRuns()), _services.GetRequiredService<PipelineRunsInHand>())
        .Start(liveFor, TestContext.Current.CancellationToken);

    /// <summary>Takes up the stored runs as the host does when it starts: a run that was cut off is replaced with a new one.</summary>
    /// <returns>The runs to start.</returns>
    public async Task<IReadOnlyList<Guid>> TakeUpStoredRuns()
    {
        var scopes = _services.GetRequiredService<IServiceScopeFactory>();
        var store = new PipelineRunRequestStore(scopes, _services.GetRequiredService<IHostPipelineRuns>());
        var taken = await new StoredRunsAtStart(store, new PipelineRunHolds(), scopes, _services.GetRequiredService<ISlotRole>(), NullLogger<StoredRunsAtStart>.Instance)
            .TakeUp(TestContext.Current.CancellationToken);
        return [.. taken.ShouldHaveSucceeded().Select(request => request.ExecutionId)];
    }

    /// <summary>Ends a run carried out at once whose host was lost.</summary>
    /// <param name="run">The run.</param>
    /// <param name="tenant">The tenant.</param>
    /// <returns>A task that completes when the run has ended.</returns>
    public async Task EndAtOnceRun(Guid run, Guid tenant)
        => (await _services.GetRequiredService<PipelineAtOnceRecovery>().EndStoppedRun(tenant, run, TestContext.Current.CancellationToken)).Settled.ShouldBeTrue();

    /// <summary>Asks to run a stored run.</summary>
    /// <param name="run">The run.</param>
    /// <param name="tenant">The tenant.</param>
    /// <returns>The answer.</returns>
    public async Task<PipelineRunGateAnswer> AskToRun(Guid run, Guid tenant)
    {
        Accessor.Current = new SystemAuthenticationContext(tenant);
        return await PipelineRunStartGate.Ask(
            _services.GetRequiredService<ISlotRole>(),
            _services.GetRequiredService<IExecutionTracker>(),
            RequestOf(run, tenant),
            NullLogger<PipelineRunHostRig>.Instance);
    }

    /// <summary>Ends a run that was stopped while it ran.</summary>
    /// <param name="run">The run.</param>
    /// <param name="tenant">The tenant.</param>
    /// <param name="stop">What stopped it.</param>
    /// <param name="reason">The reason.</param>
    /// <returns>A task that completes when the run has ended.</returns>
    public async Task Stop(Guid run, Guid tenant, IPipelineRunOutcome stop, string reason)
    {
        Accessor.Current = new SystemAuthenticationContext(tenant);
        await PipelineRequestProcessor.HandleCancellation(
            _services, _services.GetRequiredService<IHostPipelineRuns>(), RequestOf(run, tenant), null, stop, reason, null, NullLogger<PipelineRequestProcessor>.Instance);
    }

    /// <summary>Ends a run its host stopped while it ran.</summary>
    /// <param name="run">The run.</param>
    /// <param name="tenant">The tenant.</param>
    /// <returns>A task that completes when the run has ended.</returns>
    public async Task StopWithHost(Guid run, Guid tenant)
    {
        Accessor.Current = new SystemAuthenticationContext(tenant);
        var processor = new PipelineRequestProcessor(
            _services.GetRequiredService<IPipelineRunRequestStore>(), _services.GetRequiredService<IServiceScopeFactory>(), _services.GetRequiredService<IHostPipelineRuns>(),
            NullLogger<PipelineRequestProcessor>.Instance);
        _ = await processor.InterruptRun(_services, Mock.Of<IPipelineStatusBroadcaster>(), RequestOf(run, tenant), null);
    }

    /// <summary>Takes the queued runs off the queue.</summary>
    /// <returns>The runs.</returns>
    public IReadOnlyList<Guid> Queued()
    {
        List<Guid> runs = [];
        while (Queue.Reader.TryRead(out var request))
            runs.Add(request.ExecutionId);

        return runs;
    }

    private static PipelineExecutionRequest RequestOf(Guid run, Guid tenant)
        => new PipelineExecutionRequest { ExecutionId = run, PipelineId = Guid.NewGuid(), PipelineName = "nightly-load", TriggerSource = "Schedule", TenantId = tenant, RunRoles = ["DataWriter"] }
            .AsStored("Queued", true);

    private static IDataGatewayProvider OverAStoredConnection(SqlServerConfigurationGateway gateway)
    {
        var gateways = new Mock<IDataGatewayProvider>();
        gateways.Setup(provider => provider.ByName(It.IsAny<string>())).Returns(gateway);
        return gateways.Object;
    }

    // The framework's data gateway, which sends a declared store's commands to its configuration gateway.
    private static MainDataGatewayProvider OverADeclaredStore(SqlServerConfigurationGateway gateway, AuthenticationContextAccessor accessor)
    {
        var stores = new Mock<IDataStoreProvider>();
        stores.Setup(provider => provider.GetReference(PipelineRunDatabaseFixture.StoreName, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataStoreReference>.Succeeded(new DataStoreReference(PipelineRunDatabaseFixture.StoreName, Guid.NewGuid(), true)));
        var transformations = new FieldMappingTransformationResolver(
            gateway,
            new TransformationConfigurationProvider(
                NullLogger<TransformationConfigurationProvider>.Instance, gateway, "PlatformConfiguration", "transform", "Transformation", Mock.Of<IDescriptionWriter>(), Mock.Of<IDescriptionQueries>(), Mock.Of<Fdw.Services.Configuration.IRunContentSaveGate>(gate => gate.Admits(It.IsAny<Fdw.Services.Configuration.RunContentChange>(), It.IsAny<System.Threading.CancellationToken>()) == System.Threading.Tasks.Task.FromResult(Fdw.Results.Result.Succeeded()))));
        var factory = new Mock<IDataGatewayFactory>();
        factory.Setup(f => f.Create<IDataGateway>(It.IsAny<IGenericConfiguration>()))
            .Returns(() => Result<IDataGateway>.Succeeded(new DataGatewayService(
                NullLoggerFactory.Instance, Mock.Of<IDataConnectionProvider>(), Mock.Of<IPlatformConnectionProvider>(), Mock.Of<IDataSetConfigurationProvider>(),
                Mock.Of<IDomainConfigurationProvider<IDataStoreImplementationConfiguration>>(), Mock.Of<IConnectionLimitResolver>(), new ConnectionLimitCounterStore(), transformations,
                dataStoreProvider: stores.Object, authenticationContextAccessor: accessor, configurationGateways: gateway)));
        return new MainDataGatewayProvider(factory.Object, new MainDataGatewayConfiguration());
    }

    private static IHostEnvironment Environment()
    {
        var environment = new Mock<IHostEnvironment>();
        environment.SetupGet(e => e.ApplicationName).Returns(HostName);
        return environment.Object;
    }

    private static IHostConfigurationProvider Hosts(Guid hostId)
    {
        var row = new Mock<IHostImplementationConfiguration>();
        row.SetupGet(h => h.Id).Returns(hostId);
        var hosts = new Mock<IHostConfigurationProvider>();
        hosts.Setup(h => h.Get(HostName, It.IsAny<CancellationToken>())).ReturnsAsync(Result<IHostImplementationConfiguration>.Succeeded(row.Object));
        return hosts.Object;
    }

    // The framework's own tenant rule.
    private static ExecutionTenantScopes Scopes(AuthenticationContextAccessor accessor)
        => new(Mock.Of<IServerSettingConfigurationProvider>(MockBehavior.Strict), accessor, new Dictionary<string, object>(StringComparer.Ordinal), memberships: null);

    private static IPipelineRunStopCheck Stops()
    {
        var stops = new Mock<IPipelineRunStopCheck>();
        stops.Setup(s => s.Check(It.IsAny<PipelineExecutionRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<PipelineRunStopCheck>.Succeeded(PipelineRunStopCheck.Open));
        return stops.Object;
    }

    private static IEffectiveSettingsProvider Settings(int childStopWait)
    {
        var settings = new Mock<IEffectiveSettingsProvider>();
        foreach (var (name, value) in new[]
        {
            (SettingDefinitions.PipelineTriggerKeyRetentionSeconds, 86400), (SettingDefinitions.PipelineRunSlotTakeoverSeconds, TakeoverSeconds), (SettingDefinitions.MaxQueuedPipelineTriggers, 100),
            (SettingDefinitions.MaxPipelineRunRestarts, 3), (SettingDefinitions.PipelineChildStopWaitSeconds, childStopWait),
        })
        {
            settings.Setup(s => s.Read<int>(name, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(value)));
        }

        return settings.Object;
    }

    // These scenarios have no at-once run.
    private sealed class NoHalfDoneRuns : IHalfDoneRunRecords, IHalfDonePipelines
    {
        public Task<Result<HalfDoneRunRow?>> Read(Guid tenantId, Guid executionId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result> Close(Guid tenantId, Guid executionId, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<Result<HalfDonePipeline?>> RuleOf(Guid tenantId, Guid pipelineId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class NoFailureReports : IPipelineFailureReports
    {
        public Task Report(Guid pipelineId, string pipelineName, Guid executionId, Guid? tenantId, string? scheduleName, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class EndedHalfDoneRuns : IHalfDonePipelines
    {
        public Task<Result<HalfDonePipeline?>> RuleOf(Guid tenantId, Guid pipelineId, CancellationToken cancellationToken = default) => Task.FromResult(Result<HalfDonePipeline?>.Succeeded(new HalfDonePipeline("End")));
    }
}
