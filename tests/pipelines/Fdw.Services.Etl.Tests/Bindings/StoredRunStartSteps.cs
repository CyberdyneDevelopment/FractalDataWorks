using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Execution.AtOnceRecovery;
using Fdw.Services.Etl.Execution.Claims;
using Fdw.Services.Hosts.Abstractions;
using Fdw.Services.Hosts.Configuration;
using Fdw.Services.Pipelines.Abstractions.Runs;
using Fdw.Services.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>The steps of StoredRunStart.feature (FDW-10331).</summary>
[Binding]
internal sealed class StoredRunStartSteps
{
    private const string HostName = "reference-etl";

    private static readonly Guid HostId = Guid.Parse("dddddddd-0000-0000-0000-000000000001");
    private static readonly Guid Tenant = Guid.Parse("cccccccc-0000-0000-0000-000000000003");
    private static readonly Guid Run = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");

    private static readonly Guid Parent = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000009");

    private readonly Mock<IExecutionItem> _item = new();
    private readonly Mock<IDataGateway> _gateway = new();
    private readonly Mock<IExecutionTracker> _tracker = new();
    private readonly Mock<IPipelineExecutionQueue> _queue = new();
    private readonly Mock<IPipelineRuns> _starter = new();
    private readonly Mock<IPipelineRunAcceptance> _acceptance = new();
    private readonly Mock<ISlotRole> _role = new();
    private readonly PipelineRunHolds _holds = new();
    private readonly PipelineRunsInHand _inHand = new();
    private readonly List<Guid> _queued = [];
    private readonly List<PipelineStart> _started = [];

    public StoredRunStartSteps()
    {
        _role.SetupGet(r => r.SlotName).Returns("a");
        _role.Setup(r => r.BackgroundWorkMayRun()).Returns(GenericResult<bool>.Success(true));
        _queue.Setup(q => q.Enqueue(It.IsAny<PipelineExecutionRequest>(), It.IsAny<CancellationToken>()))
            .Callback((PipelineExecutionRequest request, CancellationToken _) => _queued.Add(request.ExecutionId))
            .Returns(ValueTask.FromResult(PipelineEnqueueResult.Accepted));
        _starter.Setup(s => s.Start(It.IsAny<PipelineStart>(), It.IsAny<CancellationToken>()))
            .Callback((PipelineStart start, CancellationToken _) => _started.Add(start))
            .ReturnsAsync(GenericResult<Guid>.Success(Run));
        _acceptance.Setup(a => a.Refuse(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());
        AcceptedOn("a");
    }

    [Given("a stored {string} run in the state {string}")]
    public void AStoredRun(string mode, string state)
    {
        var request = new PipelineExecutionRequest
        {
            ExecutionId = Run, PipelineId = Guid.NewGuid(), PipelineName = "nightly-load", TriggerSource = "Schedule", TenantId = Tenant, RunRoles = ["DataWriter"],
        }.AsStored(mode, true);
        var row = new EtlPipelineRunRequestRecord { ExecutionId = Run, TenantId = Tenant, Request = PipelineRunRequestJson.Write(request, NullLogger.Instance).Value.ShouldNotBeNull(), HostId = HostId };
        _gateway.Setup(g => g.Execute<IEnumerable<EtlPipelineRunRequestRecord>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<EtlPipelineRunRequestRecord>>.Success([row]));
        _item.SetupGet(i => i.Id).Returns(Run);
        _item.SetupGet(i => i.Name).Returns("nightly-load");
        _item.SetupGet(i => i.State).Returns(ExecutionStateTypes.ByName(state));
        _tracker.Setup(t => t.GetItem(Run, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IExecutionItem>.Success(_item.Object));
    }

    [Given("its parent is a {string} in the state {string}")]
    public void ItsParentIs(string type, string state)
    {
        var parent = new Mock<IExecutionItem>();
        parent.SetupGet(i => i.Id).Returns(Parent);
        parent.SetupGet(i => i.ItemType).Returns(ExecutionItemTypes.ByName(type));
        parent.SetupGet(i => i.State).Returns(ExecutionStateTypes.ByName(state));
        _item.SetupGet(i => i.ParentId).Returns(Parent);
        _tracker.Setup(t => t.GetItem(Parent, It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult<IExecutionItem>.Success(parent.Object));
    }

    [Given("this host has the parent in hand")]
    public void TheParentIsInHand() => _inHand.Take(Parent);

    [Given("the starting copy's role is standby")]
    public void TheRoleIsStandby() => _role.Setup(r => r.BackgroundWorkMayRun()).Returns(GenericResult<bool>.Success(false));

    [Given("the starting copy's role is unreadable")]
    public void TheRoleIsUnreadable() => _role.Setup(r => r.BackgroundWorkMayRun()).Returns(GenericResult<bool>.Failure(PipelineRunRecoveryLog.StoreNotNamed(NullLogger.Instance)));

    [Given("this host has the run in hand")]
    public void TheRunIsInHand() => _inHand.Take(Run);

    [Given("the run starter refuses the run")]
    public void TheStarterRefuses() => _starter.Setup(s => s.Start(It.IsAny<PipelineStart>(), It.IsAny<CancellationToken>()))
        .ReturnsAsync(GenericResult<Guid>.Failure(PipelineRunRecoveryLog.StoreNotNamed(NullLogger.Instance)));

    [Given("the run was accepted on the other slot")]
    public void AcceptedOnTheOtherSlot() => AcceptedOn("b");

    [When("the live copy looks for stored runs")]
    [When("the copy looks for stored runs")]
    public async Task TheCopyLooksForStoredRuns()
    {
        var gateways = new Mock<IDataGatewayProvider>();
        gateways.Setup(provider => provider.ByName(It.IsAny<string>())).Returns(_gateway.Object);
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupProperty(a => a.Current);
        var environment = new Mock<IHostEnvironment>();
        environment.SetupGet(e => e.ApplicationName).Returns(HostName);
        var hosts = new Mock<IHostConfigurationProvider>();
        hosts.Setup(h => h.Get(HostName, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IHostImplementationConfiguration>.Success(new HostImplementationConfiguration { Id = HostId, Name = HostName }));
        var settings = new Mock<IEffectiveSettingsProvider> { DefaultValueProvider = global::Fdw.Tests.UnstatedSettingsProvider.Instance };
        await using var services = new ServiceCollection().AddSingleton(gateways.Object).AddSingleton(accessor.Object).AddSingleton(environment.Object).AddSingleton(hosts.Object)
            .AddSingleton(settings.Object).AddSingleton(_tracker.Object).AddSingleton(_role.Object).AddSingleton(_starter.Object).AddSingleton(_acceptance.Object).BuildServiceProvider();
        var starter = new PipelineStoredRunStarter(
            services.GetRequiredService<IServiceScopeFactory>(), new StatedPipelineRuns("Ops"), _queue.Object, _holds, Mock.Of<IPipelineRunRequestStore>(),
            new PipelineAtOnceRecovery(new NoHalfDoneRuns(), new NoHalfDoneRuns()), _inHand);
        using var service = new PipelineStoredRunStartService(starter, PipelineRunClaimSettingsHolder.Of(new PipelineRunClaimSettings(60, 20, 5, 1000)), _role.Object, TimeProvider.System);

        await service.Pass(TestContext.Current.CancellationToken);
    }

    [Then("the run is put on the queue")]
    public void TheRunIsQueued()
    {
        _queued.ShouldBe([Run]);
        _started.ShouldBeEmpty();
    }

    [Then("the run is given to the run starter")]
    public void TheRunIsStarted()
    {
        _queued.ShouldBeEmpty();
        var opened = _started.ShouldHaveSingleItem().Opened.ShouldNotBeNull();
        opened.ExecutionId.ShouldBe(Run);
        opened.IsStored.ShouldBeTrue();
    }

    [Then("no stored run is started")]
    public void NothingIsStarted()
    {
        _queued.ShouldBeEmpty();
        _started.ShouldBeEmpty();
    }

    [Then("the run is held for approval")]
    public void TheRunIsHeld() => _holds.Take(Run).ShouldNotBeNull().ExecutionId.ShouldBe(Run);

    [Then("the run is taken back")]
    public void TheRunIsTakenBack() => _acceptance.Verify(a => a.Refuse(Run, "PipelineRunRefused", It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);

    private void AcceptedOn(string slot)
        => _gateway.Setup(g => g.Execute<IEnumerable<EtlPipelineExecutionRecord>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<EtlPipelineExecutionRecord>>.Success(
                [new EtlPipelineExecutionRecord { Id = Run, PipelineName = "nightly-load", TenantId = Tenant, Status = "Scheduled", ExecutingSlot = slot }]));

    // No scenario ends an at-once run.
    private sealed class NoHalfDoneRuns : IHalfDoneRunRecords, IHalfDonePipelines
    {
        public Task<IGenericResult<HalfDoneRunRow?>> Read(Guid tenantId, Guid executionId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IGenericResult> Close(Guid tenantId, Guid executionId, string reason, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IGenericResult<HalfDonePipeline?>> RuleOf(Guid tenantId, Guid pipelineId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }
}
