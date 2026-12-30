using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.Evaluations;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Settings;
using Fdw.Services.Authentication.Abstractions.Security;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>The steps of StoredRunOnTheQueue.feature (FDW-10331).</summary>
[Binding]
internal sealed class StoredRunOnTheQueueSteps
{
    private readonly Mock<IPipelineRunRequestStore> _store = new();
    private readonly Mock<IExecutionTracker> _tracker = new();
    private readonly Mock<ISlotRole> _role = new();
    private readonly PipelineRunsInHand _inHand = new();
    private readonly PipelineExecutionRequest _run = Request().AsStored("Queued", true);
    private readonly List<PipelineEnqueueResult> _answers = [];
    private PipelineExecutionQueue? _queue;
    private PipelineRunGateAnswer? _gate;
    private PipelineExecutionRequest? _read;

    public StoredRunOnTheQueueSteps()
    {
        _store.Setup(s => s.Record(It.IsAny<PipelineExecutionRequest>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        _role.Setup(r => r.BackgroundWorkMayRun()).Returns(Result<bool>.Succeeded(true));
    }

    private PipelineExecutionQueue Queue => _queue.ShouldNotBeNull();

    [Given("a queue with room for {int} runs")]
    public async Task AQueue(int capacity)
    {
        var settings = new Mock<IEffectiveSettingsProvider> { DefaultValueProvider = global::Fdw.Tests.UnstatedSettingsProvider.Instance };
        settings.Setup(s => s.Read<int>(SettingDefinitions.MaxQueuedPipelineTriggers, null, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(capacity)));
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupProperty(a => a.Current);
        var stops = new Mock<IPipelineRunStopCheck>();
        stops.Setup(s => s.Check(It.IsAny<PipelineExecutionRequest>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result<PipelineRunStopCheck>.Succeeded(PipelineRunStopCheck.Open));
        _queue = new PipelineExecutionQueue(_store.Object, stops.Object, _inHand);
        await using var services = new ServiceCollection().AddSingleton(settings.Object).AddSingleton(accessor.Object).BuildServiceProvider();
        var opened = await _queue.Open(services.GetRequiredService<IServiceScopeFactory>(), TestContext.Current.CancellationToken);
        opened.IsSuccess.ShouldBeTrue(opened.CurrentMessage);
    }

    [Given("another run fills the queue")]
    public async Task AnotherRunFillsTheQueue()
        => (await Queue.Enqueue(Request().AsStored("Queued", true), TestContext.Current.CancellationToken)).IsAccepted.ShouldBeTrue();

    [Given("a stored run whose record is {string}")]
    public void ARunWhoseRecordIs(string state)
    {
        var item = new Mock<IExecutionItem>();
        item.SetupGet(i => i.State).Returns(ExecutionStateTypes.ByName(state));
        _tracker.Setup(t => t.GetItem(_run.ExecutionId, It.IsAny<CancellationToken>())).ReturnsAsync(Result<IExecutionItem>.Succeeded(item.Object));
        _tracker.Setup(t => t.TransitionState(_run.ExecutionId, ExecutionStateTypes.Triggered, It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(string.Equals(state, ExecutionStateTypes.Scheduled.Name, StringComparison.Ordinal)
                ? Result.Succeeded()
                : Failure.From(PipelineRunRecoveryLog<StoredRunOnTheQueueSteps>.RunNotTakenBack(NullLogger<StoredRunOnTheQueueSteps>.Instance, _run.ExecutionId, state)));
    }

    [Given("the starter's copy is standby")]
    public void TheCopyIsStandby() => _role.Setup(r => r.BackgroundWorkMayRun()).Returns(Result<bool>.Succeeded(false));

    [When("a stored run is queued")]
    public async Task TheRunIsQueued() => _answers.Add(await Queue.Enqueue(_run, TestContext.Current.CancellationToken));

    [When("a stored run is queued twice")]
    public async Task TheRunIsQueuedTwice()
    {
        await TheRunIsQueued();
        await TheRunIsQueued();
    }

    [When("a starter asks to run it")]
    public async Task AStarterAsks() => _gate = await PipelineRunStartGate.Ask(_role.Object, _tracker.Object, _run, NullLogger<StoredRunOnTheQueueSteps>.Instance);

    [When("a stored request of the mode {string} that starts on the live copy is written and read")]
    public void ARequestIsWrittenAndRead(string mode)
    {
        var text = PipelineRunRequestJson.Write(Request().AsStored(mode, true), NullLogger<StoredRunOnTheQueueSteps>.Instance);
        var read = PipelineRunRequestJson.Read(_run.ExecutionId, text.ShouldHaveSucceeded().ShouldNotBeNull(), null, NullLogger<StoredRunOnTheQueueSteps>.Instance);
        _read = read.ShouldHaveSucceeded();
    }

    [Then("both calls are accepted and the queue holds the run once")]
    public void TheQueueHoldsTheRunOnce()
    {
        _answers.Count.ShouldBe(2);
        _answers.ShouldAllBe(answer => answer.IsAccepted);
        Queue.Reader.TryRead(out var queued).ShouldBeTrue();
        queued.ShouldNotBeNull().ExecutionId.ShouldBe(_run.ExecutionId);
        Queue.Reader.TryRead(out _).ShouldBeFalse();
    }

    [Then("its request was not stored again")]
    public void TheRequestWasNotStoredAgain() => _store.Verify(s => s.Record(It.IsAny<PipelineExecutionRequest>(), It.IsAny<CancellationToken>()), Times.Never);

    [Then("the queue refuses the run and its request stays stored")]
    public void TheQueueRefusesTheRun()
    {
        _answers.ShouldHaveSingleItem().Code.ShouldBe(PipelineEnqueueResult.QueueFullCode);
        _store.Verify(s => s.Forget(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Then("the run is no longer in hand")]
    public void TheRunIsNotInHand() => _inHand.Holds(_run.ExecutionId).ShouldBeFalse();

    [Then("the starter may run it")]
    public void MayRunIt() => _gate.ShouldBe(PipelineRunGateAnswer.Run);

    [Then("the starter leaves it and keeps the claim")]
    public void KeepsTheClaim() => _gate.ShouldBe(PipelineRunGateAnswer.RunsElsewhere);

    [Then("the starter leaves it and gives back the claim")]
    public void GivesBackTheClaim() => _gate.ShouldBe(PipelineRunGateAnswer.Leave);

    [Then("the record was not changed")]
    public void TheRecordWasNotChanged() => _tracker.Verify(
        t => t.TransitionState(It.IsAny<Guid>(), It.IsAny<IExecutionStateType>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);

    [Then("the request read has the mode {string} and starts on the live copy")]
    public void TheRequestReadHas(string mode)
    {
        var read = _read.ShouldNotBeNull();
        read.RunMode.ShouldBe(mode);
        read.StartsOnLiveCopy.ShouldBeTrue();
        read.IsStored.ShouldBeTrue();
    }

    private static PipelineExecutionRequest Request() => new()
    {
        ExecutionId = Guid.NewGuid(), PipelineId = Guid.NewGuid(), PipelineName = "nightly-load", TriggerSource = "Schedule", TenantId = Guid.NewGuid(), RunRoles = ["DataWriter"],
    };
}
