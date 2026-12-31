using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Messages;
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
    private Result? _refusal;
    private readonly HalfDoneRuns _halfDone = new();
    private readonly Mock<IPipelineRunRequestStore> _requests = new();
    private readonly Mock<IPipelineRunClaimReader> _claims = new();

    public StoredRunStartSteps()
    {
        _role.SetupGet(r => r.SlotName).Returns("a");
        _role.Setup(r => r.BackgroundWorkMayRun()).Returns(Result<bool>.Succeeded(true));
        _queue.Setup(q => q.Enqueue(It.IsAny<PipelineExecutionRequest>(), It.IsAny<CancellationToken>()))
            .Callback((PipelineExecutionRequest request, CancellationToken _) => _queued.Add(request.ExecutionId))
            .Returns(ValueTask.FromResult(PipelineEnqueueResult.Accepted));
        _starter.Setup(s => s.Start(It.IsAny<PipelineStart>(), It.IsAny<CancellationToken>()))
            .Callback((PipelineStart start, CancellationToken _) => _started.Add(start))
            .ReturnsAsync(Result<Guid>.Succeeded(Run));
        _acceptance.Setup(a => a.Refuse(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        AcceptedOn("a");
    }

    [Given("a stored {string} run in the state {string}")]
    public void AStoredRun(string mode, string state)
    {
        var request = new PipelineExecutionRequest
        {
            ExecutionId = Run, PipelineId = Guid.NewGuid(), PipelineName = "nightly-load", TriggerSource = "Schedule", TenantId = Tenant, RunRoles = ["DataWriter"],
        }.AsStored(mode, true);
        var row = new EtlPipelineRunRequestRecord { ExecutionId = Run, TenantId = Tenant, Request = PipelineRunRequestJson.Write(request, NullLogger<StoredRunStartSteps>.Instance).ShouldHaveSucceeded().ShouldNotBeNull(), HostId = HostId };
        _gateway.Setup(g => g.Execute<IEnumerable<EtlPipelineRunRequestRecord>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<EtlPipelineRunRequestRecord>>.Succeeded([row]));
        _item.SetupGet(i => i.Id).Returns(Run);
        _item.SetupGet(i => i.Name).Returns("nightly-load");
        _item.SetupGet(i => i.State).Returns(ExecutionStateTypes.ByName(state));
        _tracker.Setup(t => t.GetItem(Run, It.IsAny<CancellationToken>())).ReturnsAsync(Result<IExecutionItem>.Succeeded(_item.Object));
        _requests.Setup(r => r.Forget(Run, It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
    }

    [Given("the run started {int} seconds ago")]
    public void TheRunStarted(int seconds) => _item.SetupGet(i => i.StartedAt).Returns(TimeProvider.System.GetUtcNow().AddSeconds(-seconds));

    [Given("the claim of the run {string}")]
    public void TheClaimOfTheRun(string claim)
    {
        Result<bool> held = string.Equals(claim, "cannot be read", StringComparison.Ordinal)
            ? Failure.From(PipelineRunRecoveryLog<PipelineRunRequestStore>.StoreNotNamed(NullLogger<PipelineRunRequestStore>.Instance))
            : Result<bool>.Succeeded(string.Equals(claim, "is held", StringComparison.Ordinal));
        _claims.Setup(c => c.IsHeld(Tenant, Run, It.IsAny<CancellationToken>())).ReturnsAsync(held);
    }

    [Given("its parent is a {string} in the state {string}")]
    public void ItsParentIs(string type, string state)
    {
        var parent = new Mock<IExecutionItem>();
        parent.SetupGet(i => i.Id).Returns(Parent);
        parent.SetupGet(i => i.ItemType).Returns(ExecutionItemTypes.ByName(type));
        parent.SetupGet(i => i.State).Returns(ExecutionStateTypes.ByName(state));
        _item.SetupGet(i => i.ParentId).Returns(Parent);
        _tracker.Setup(t => t.GetItem(Parent, It.IsAny<CancellationToken>())).ReturnsAsync(Result<IExecutionItem>.Succeeded(parent.Object));
    }

    [Given("this host has the parent in hand")]
    public void TheParentIsInHand() => _inHand.Take(Parent);

    [Given("the starting copy's role is standby")]
    public void TheRoleIsStandby() => _role.Setup(r => r.BackgroundWorkMayRun()).Returns(Result<bool>.Succeeded(false));

    [Given("the starting copy's role is unreadable")]
    public void TheRoleIsUnreadable() => _role.Setup(r => r.BackgroundWorkMayRun()).Returns(Failure.From(PipelineRunRecoveryLog<StoredRunStartSteps>.StoreNotNamed(NullLogger<StoredRunStartSteps>.Instance)));

    [Given("this host has the run in hand")]
    public void TheRunIsInHand() => _inHand.Take(Run);

    [Given("the run starter refuses the run")]
    public void TheStarterRefuses() => _starter.Setup(s => s.Start(It.IsAny<PipelineStart>(), It.IsAny<CancellationToken>()))
        .ReturnsAsync(Failure.From(PipelineRunRecoveryLog<StoredRunStartSteps>.StoreNotNamed(NullLogger<StoredRunStartSteps>.Instance)));

    [Given("the run starter refuses the run because its grant cannot be read: {string}")]
    public async Task TheStarterRefusesForTheGrant(string cause)
    {
        var grants = new Mock<IRunGrants>();
        grants.Setup(g => g.Read(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage(MessageSeverity.Error, cause, "STORE-71000")));
        var judged = await new GrantedRunPerson(grants.Object, Mock.Of<IServiceProvider>(), TimeProvider.System)
            .Judge(new GrantedRunStart(Guid.NewGuid(), "nightly-load", Tenant, ["DataWriter"]), TestContext.Current.CancellationToken);
        _refusal = judged.PassUp();
        _starter.Setup(s => s.Start(It.IsAny<PipelineStart>(), It.IsAny<CancellationToken>())).ReturnsAsync(judged.PassUp<Guid>());
    }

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
            .ReturnsAsync(Result<IHostImplementationConfiguration>.Succeeded(new HostImplementationConfiguration { Id = HostId, Name = HostName }));
        var settings = new Mock<IEffectiveSettingsProvider> { DefaultValueProvider = global::Fdw.Tests.UnstatedSettingsProvider.Instance };
        await using var services = new ServiceCollection().AddSingleton(gateways.Object).AddSingleton(accessor.Object).AddSingleton(environment.Object).AddSingleton(hosts.Object)
            .AddSingleton(settings.Object).AddSingleton(_tracker.Object).AddSingleton(_role.Object).AddSingleton(_starter.Object).AddSingleton(_acceptance.Object)
            .AddSingleton(_claims.Object).AddSingleton(TimeProvider.System).AddSingleton(PipelineRunClaimSettingsHolder.Of(new PipelineRunClaimSettings(60, 20, 5, 1000))).BuildServiceProvider();
        var starter = new PipelineStoredRunStarter(
            services.GetRequiredService<IServiceScopeFactory>(), new StatedPipelineRuns("Ops"), _queue.Object, _holds, _requests.Object,
            new PipelineAtOnceRecovery(_halfDone, _halfDone), _inHand);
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

    [Then("the run is taken back with the text and the code of the grant's refusal, without {string}")]
    public void TheRunIsTakenBackWithTheRefusal(string cause)
    {
        var refusal = _refusal.ShouldNotBeNull();
        var reason = FailureRecordText.Of(refusal);
        reason.ShouldEndWith($"({refusal.FirstFailureMessage().ShouldNotBeNull().Code})");
        reason.ShouldNotContain(cause);
        _acceptance.Verify(a => a.Refuse(Run, "PipelineRunRefused", reason, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Then("the run is left as it is")]
    public void TheRunIsLeft()
    {
        _halfDone.Closed.ShouldBeEmpty();
        _requests.Verify(r => r.Forget(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Then("the run is ended as half-done")]
    public void TheRunIsEnded()
    {
        _halfDone.Closed.ShouldBe([Run]);
        _requests.Verify(r => r.Forget(Run, It.IsAny<CancellationToken>()), Times.Once);
    }

    private void AcceptedOn(string slot)
        => _gateway.Setup(g => g.Execute<IEnumerable<EtlPipelineExecutionRecord>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<EtlPipelineExecutionRecord>>.Succeeded(
                [new EtlPipelineExecutionRecord { Id = Run, PipelineName = "nightly-load", TenantId = Tenant, Status = "Scheduled", ExecutingSlot = slot }]));

    private sealed class HalfDoneRuns : IHalfDoneRunRecords, IHalfDonePipelines
    {
        public List<Guid> Closed { get; } = [];

        public Task<Result<HalfDoneRunRow?>> Read(Guid tenantId, Guid executionId, CancellationToken cancellationToken = default)
            => Task.FromResult(Result<HalfDoneRunRow?>.Succeeded(new HalfDoneRunRow(executionId, "nightly-load", Guid.NewGuid(), "AtOnce", true)));

        public Task<Result> Close(Guid tenantId, Guid executionId, string reason, CancellationToken cancellationToken = default)
        {
            Closed.Add(executionId);
            return Task.FromResult(Result.Succeeded());
        }

        public Task<Result<HalfDonePipeline?>> RuleOf(Guid tenantId, Guid pipelineId, CancellationToken cancellationToken = default)
            => Task.FromResult(Result<HalfDonePipeline?>.Succeeded(new HalfDonePipeline("End")));
    }
}
