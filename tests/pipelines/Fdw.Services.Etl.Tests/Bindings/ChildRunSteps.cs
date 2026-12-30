using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Etl.Projects.Abstractions;
using Fdw.Services.Etl.Tests.Execution;
using Fdw.Services.Pipelines.Abstractions.Runs;
using Fdw.Services.Pipelines.Notifications;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>The steps of ChildRun.feature (FDW-10386).</summary>
[Binding]
internal sealed class ChildRunSteps
{
    private static readonly Guid Parent = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000009");
    private static readonly Guid Tenant = Guid.Parse("cccccccc-0000-0000-0000-000000000003");

    private readonly Mock<IExecutionTracker> _tracker = new();
    private readonly Mock<IPipelineExecutionQueue> _queue = new();
    private readonly Mock<IPipelineRunAcceptance> _acceptance = new();
    private readonly Mock<IExecutionCompletionSignaler> _signaler = new();
    private readonly Mock<IEffectiveSettingsProvider> _settings = new() { DefaultValueProvider = global::Fdw.Tests.UnstatedSettingsProvider.Instance };
    private readonly List<PipelineRunToAccept> _stored = [];
    private readonly List<PipelineExecutionRequest> _queued = [];
    private Result<Guid>? _started;

    public ChildRunSteps()
    {
        var parent = new Mock<IExecutionItem>();
        parent.SetupGet(i => i.Id).Returns(Parent);
        parent.SetupGet(i => i.Parameters).Returns(new Dictionary<string, object?>(StringComparer.Ordinal) { ["PipelineName"] = "nightly-load" });
        _tracker.Setup(t => t.GetItem(Parent, It.IsAny<CancellationToken>())).ReturnsAsync(Result<IExecutionItem>.Succeeded(parent.Object));
        _settings.Setup(s => s.Read<int>(SettingDefinitions.MaxPipelineChainDepth, It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(10)));
        _acceptance.Setup(a => a.Accept(It.IsAny<PipelineRunToAccept>(), It.IsAny<CancellationToken>()))
            .Callback((PipelineRunToAccept run, CancellationToken _) => _stored.Add(run))
            .ReturnsAsync((PipelineRunToAccept run, CancellationToken _) => Result<PipelineRunAccepted>.Succeeded(
                new PipelineRunAccepted(run.Request.ExecutionId, run.Request.AsStored(run.RunMode, !run.StaysOnThisCopy), null)));
        _acceptance.Setup(a => a.Refuse(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
        QueueAnswers(PipelineEnqueueResult.Accepted);
    }

    [Given("the run cannot be stored")]
    public void TheRunCannotBeStored() => _acceptance.Setup(a => a.Accept(It.IsAny<PipelineRunToAccept>(), It.IsAny<CancellationToken>()))
        .ReturnsAsync(Failure.From(PipelineRunRecoveryLog<ChildRunSteps>.StoreNotNamed(NullLogger<ChildRunSteps>.Instance)));

    [Given("the queue is full")]
    public void TheQueueIsFull() => QueueAnswers(PipelineEnqueueResult.Full("The queue is full"));

    [Given("the queue cannot take")]
    public void TheQueueCannotTake() => _queue.Setup(q => q.Enqueue(It.IsAny<PipelineExecutionRequest>(), It.IsAny<CancellationToken>()))
        .Throws(new InvalidOperationException("The evaluations could not be read"));

    [Given("the run cannot be taken back")]
    public void TheRunCannotBeTakenBack() => _acceptance
        .Setup(a => a.Refuse(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
        .ReturnsAsync(Failure.From(PipelineRunRecoveryLog<ChildRunSteps>.StoreNotNamed(NullLogger<ChildRunSteps>.Instance)));

    [When("a run starts a pipeline and waits for it")]
    public async Task ARunStartsAPipeline()
    {
        var runner = new QueuedPipelineRunner(
            _tracker.Object, Mock.Of<IDataGatewayProvider>(), _queue.Object, new PipelineRunScheduler(TimeProvider.System), Mock.Of<IPipelineStatusBroadcaster>(), TestRunOrigins.Create(),
            _settings.Object, new StatedPipelineRuns("Ops"), _acceptance.Object, _signaler.Object, NullLogger<QueuedPipelineRunner>.Instance);
        var pipeline = new GraphPipelineConfiguration { IsEnabled = true, Id = Guid.NewGuid(), Name = "daily-report", Implementation = "Graph" };

        _started = await runner.Start(
            new PipelineStart
            {
                PipelineId = pipeline.Id, TriggerSource = "Pipeline:nightly-load", TenantId = Tenant, RunRoles = ["etl-runner"], Parameters = [], AwaitCompletion = true,
                ParentExecutionId = Parent,
            },
            pipeline,
            TestContext.Current.CancellationToken);
    }

    [Then("the run was stored under its parent, for this copy only, and queued as stored")]
    public void TheRunWasStoredThenQueued()
    {
        var stored = _stored.ShouldHaveSingleItem();
        stored.ParentExecutionId.ShouldBe(Parent);
        stored.StaysOnThisCopy.ShouldBeTrue();
        stored.RunMode.ShouldBe("Queued");
        var queued = _queued.ShouldHaveSingleItem();
        queued.ExecutionId.ShouldBe(stored.Request.ExecutionId);
        queued.IsStored.ShouldBeTrue();
        queued.StartsOnLiveCopy.ShouldBeFalse();
    }

    [Then("the starter is answered the run")]
    public void TheStarterIsAnsweredTheRun()
    {
        var started = _started.ShouldNotBeNull();
        started.ShouldHaveSucceeded().ShouldBe(_stored.ShouldHaveSingleItem().Request.ExecutionId);
    }

    [Then("the start is refused and nothing was queued")]
    public void TheStartIsRefused()
    {
        _started.ShouldNotBeNull().IsFailure.ShouldBeTrue();
        _queued.ShouldBeEmpty();
    }

    [Then("the run was taken back with the code {string} and the start is refused")]
    public void TheRunWasTakenBack(string code)
    {
        _started.ShouldNotBeNull().IsFailure.ShouldBeTrue();
        var run = _stored.ShouldHaveSingleItem().Request.ExecutionId;
        _acceptance.Verify(a => a.Refuse(run, code, It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);
        _signaler.Verify(s => s.Deregister(run), Times.Once);
    }

    [Then("its completion is still kept")]
    public void ItsCompletionIsKept() => _signaler.Verify(s => s.Deregister(It.IsAny<Guid>()), Times.Never);

    private void QueueAnswers(PipelineEnqueueResult answer) => _queue.Setup(q => q.Enqueue(It.IsAny<PipelineExecutionRequest>(), It.IsAny<CancellationToken>()))
        .Callback((PipelineExecutionRequest request, CancellationToken _) => _queued.Add(request))
        .Returns(ValueTask.FromResult(answer));
}
