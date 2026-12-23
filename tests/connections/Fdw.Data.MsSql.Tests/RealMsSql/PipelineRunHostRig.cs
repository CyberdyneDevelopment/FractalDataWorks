using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.Evaluations;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Execution.AtOnceRecovery;
using Fdw.Services.Hosts.Abstractions;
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

    private PipelineRunHostRig(ServiceProvider services, SqlServerConfigurationGateway gateway)
    {
        _services = services;
        Gateway = gateway;
    }

    public SqlServerConfigurationGateway Gateway { get; }

    public IPipelineRunAcceptance Acceptance => _services.GetRequiredService<IPipelineRunAcceptance>();

    public PipelineExecutionQueue Queue => _services.GetRequiredService<PipelineExecutionQueue>();

    public static async Task<PipelineRunHostRig> Create(PipelineRunDatabaseFixture database, Guid tenant, Guid hostId, string? slot = null)
    {
        var gateway = new SqlServerConfigurationGateway(await database.Store(), database.Open) { KeepsSingleStatements = true };
        var gateways = new Mock<IDataGatewayProvider>();
        gateways.Setup(provider => provider.ByName(It.IsAny<string>())).Returns(gateway);
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupProperty(a => a.Current);
        var runs = new Mock<IHostPipelineRuns>();
        runs.SetupGet(r => r.HostName).Returns(HostName);
        runs.SetupGet(r => r.OperationalConnection).Returns(PipelineRunDatabaseFixture.StoreName);
        runs.SetupGet(r => r.HostsAtOnceRuns).Returns(true);
        runs.SetupGet(r => r.HostsQueuedRuns).Returns(true);
        var role = new Mock<ISlotRole>();
        role.SetupGet(r => r.SlotName).Returns(slot);
        role.Setup(r => r.BackgroundWorkMayRun()).Returns(GenericResult<bool>.Success(true));
        var requests = new Mock<IPipelineRunRequestStore>();
        var environment = Environment();
        var hosts = Hosts(hostId);
        var tracker = new ExecutionTrackingService(gateways.Object, NullLoggerFactory.Instance, accessor.Object, Scopes(tenant), PipelineRunDatabaseFixture.StoreName, eventAttempts: 3);
        var inHand = new PipelineRunsInHand();
        var queue = new PipelineExecutionQueue(requests.Object, Stops(), inHand);
        var settings = Settings();

        var services = new ServiceCollection()
            .AddSingleton(gateways.Object).AddSingleton(accessor.Object).AddSingleton(runs.Object).AddSingleton(role.Object).AddSingleton(environment).AddSingleton(hosts)
            .AddSingleton<IExecutionTracker>(tracker).AddSingleton(inHand).AddSingleton(queue).AddSingleton(settings).AddSingleton(requests.Object)
            .AddSingleton<IPipelineRunAcceptance>(new PipelineRunAcceptance(
                tracker, tracker, gateways.Object, runs.Object, hosts, accessor.Object, environment, new PipelineRunOrigins(environment, role.Object), role.Object, settings, inHand,
                TimeProvider.System))
            .BuildServiceProvider();
        var opened = await queue.Open(services.GetRequiredService<IServiceScopeFactory>(), TestContext.Current.CancellationToken);
        opened.IsSuccess.ShouldBeTrue(opened.CurrentMessage);
        return new PipelineRunHostRig(services, gateway);
    }

    /// <summary>Looks for the fire's earlier run and accepts a new one when there is none, as the trigger does.</summary>
    /// <param name="key">The key of the fire.</param>
    /// <returns>The run and whether this call stored it.</returns>
    public async Task<IGenericResult<(Guid Run, bool IsNew)>> Fire(PipelineFireKey key)
    {
        var earlier = await Acceptance.EarlierRun(key, TestContext.Current.CancellationToken);
        if (earlier.IsFailure)
            return earlier.ToNewResult<(Guid, bool)>();

        return earlier.Value is { } run ? GenericResult<(Guid, bool)>.Success((run, false)) : await Accept(key);
    }

    /// <summary>Accepts a run of the fire.</summary>
    /// <param name="key">The key of the fire.</param>
    /// <returns>The run and whether this call stored it.</returns>
    public async Task<IGenericResult<(Guid Run, bool IsNew)>> Accept(PipelineFireKey key)
    {
        var request = new PipelineExecutionRequest
        {
            ExecutionId = Guid.CreateVersion7(), PipelineId = Guid.NewGuid(), PipelineName = "nightly-load", TriggerSource = "Schedule", TenantId = key.TenantId, RunRoles = ["DataWriter"],
        };
        var accepted = await Acceptance.Accept(
            new PipelineRunToAccept { Request = request, RunMode = "Queued", ItemName = "nightly-load", Facts = new Dictionary<string, object?>(StringComparer.Ordinal), Key = key },
            TestContext.Current.CancellationToken);
        if (accepted.IsFailure)
            return accepted.ToNewResult<(Guid, bool)>();

        using var run = accepted.Value.ShouldNotBeNull();
        return GenericResult<(Guid, bool)>.Success((run.ExecutionId, run.Request is not null));
    }

    /// <summary>Accepts a run another run started.</summary>
    /// <param name="parent">The run that started it.</param>
    /// <param name="tenant">The tenant.</param>
    /// <returns>The run.</returns>
    public async Task<IGenericResult<Guid>> AcceptUnder(Guid parent, Guid tenant)
    {
        var accepted = await Acceptance.Accept(
            new PipelineRunToAccept
            {
                Request = new PipelineExecutionRequest
                {
                    ExecutionId = Guid.CreateVersion7(), PipelineId = Guid.NewGuid(), PipelineName = "daily-report", TriggerSource = "Pipeline:nightly-load", TenantId = tenant,
                    RunRoles = ["DataWriter"],
                },
                RunMode = "Queued", ItemName = "daily-report", Facts = new Dictionary<string, object?>(StringComparer.Ordinal), ParentExecutionId = parent, StaysOnThisCopy = true,
            },
            TestContext.Current.CancellationToken);
        if (accepted.IsFailure)
            return accepted.ToNewResult<Guid>();

        using var run = accepted.Value.ShouldNotBeNull();
        return GenericResult<Guid>.Success(run.ExecutionId);
    }

    /// <summary>Starts the stored runs nobody has in hand.</summary>
    /// <param name="liveFor">How long the host has been live.</param>
    /// <returns>A task that completes with the pass.</returns>
    public Task StartStoredRuns(TimeSpan liveFor) => new PipelineStoredRunStarter(
        _services.GetRequiredService<IServiceScopeFactory>(), _services.GetRequiredService<IHostPipelineRuns>(), Queue, new PipelineRunHolds(),
        _services.GetRequiredService<IPipelineRunRequestStore>(), new PipelineAtOnceRecovery(new NoHalfDoneRuns(), new NoHalfDoneRuns()), _services.GetRequiredService<PipelineRunsInHand>())
        .Start(liveFor, TestContext.Current.CancellationToken);

    /// <summary>Asks to run a stored run.</summary>
    /// <param name="run">The run.</param>
    /// <param name="tenant">The tenant.</param>
    /// <returns>The answer.</returns>
    public Task<PipelineRunGateAnswer> AskToRun(Guid run, Guid tenant) => PipelineRunStartGate.Ask(
        _services.GetRequiredService<ISlotRole>(),
        _services.GetRequiredService<IExecutionTracker>(),
        new PipelineExecutionRequest { ExecutionId = run, PipelineId = Guid.NewGuid(), PipelineName = "nightly-load", TriggerSource = "Schedule", TenantId = tenant, RunRoles = ["DataWriter"] }
            .AsStored("Queued", true),
        NullLogger.Instance);

    /// <summary>Takes the queued runs off the queue.</summary>
    /// <returns>The runs.</returns>
    public IReadOnlyList<Guid> Queued()
    {
        List<Guid> runs = [];
        while (Queue.Reader.TryRead(out var request))
            runs.Add(request.ExecutionId);

        return runs;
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
        hosts.Setup(h => h.Get(HostName, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IHostImplementationConfiguration>.Success(row.Object));
        return hosts.Object;
    }

    private static IExecutionTenantScopes Scopes(Guid tenant)
    {
        var scopes = new Mock<IExecutionTenantScopes>();
        scopes.Setup(s => s.ToReadItems(It.IsAny<IAuthenticationContext?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<ExecutionTenantScope>.Success(ExecutionTenantScope.Only(tenant)));
        scopes.Setup(s => s.ToChangeItems(It.IsAny<IAuthenticationContext?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<ExecutionTenantScope>.Success(ExecutionTenantScope.Only(tenant)));
        return scopes.Object;
    }

    private static IPipelineRunStopCheck Stops()
    {
        var stops = new Mock<IPipelineRunStopCheck>();
        stops.Setup(s => s.Check(It.IsAny<PipelineExecutionRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<PipelineRunStopCheck>.Success(PipelineRunStopCheck.Open));
        return stops.Object;
    }

    private static IEffectiveSettingsProvider Settings()
    {
        var settings = new Mock<IEffectiveSettingsProvider>();
        foreach (var (name, value) in new[]
        {
            (SettingDefinitions.PipelineTriggerKeyRetentionSeconds, 86400), (SettingDefinitions.PipelineRunSlotTakeoverSeconds, TakeoverSeconds), (SettingDefinitions.MaxQueuedPipelineTriggers, 100),
        })
        {
            settings.Setup(s => s.Read<int>(name, null, null, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<StatedSetting<int>>.Success(StatedSetting<int>.Of(value)));
        }

        return settings.Object;
    }

    // These scenarios have no at-once run.
    private sealed class NoHalfDoneRuns : IHalfDoneRunRecords, IHalfDonePipelines
    {
        public Task<IGenericResult<HalfDoneRunRow?>> Read(Guid tenantId, Guid executionId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IGenericResult> Close(Guid tenantId, Guid executionId, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IGenericResult<string?>> RuleOf(Guid tenantId, string pipelineName, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
