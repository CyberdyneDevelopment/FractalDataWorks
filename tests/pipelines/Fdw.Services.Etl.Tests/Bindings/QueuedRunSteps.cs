using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Etl.Projects.Abstractions;
using Fdw.Services.Etl.Tests.Execution;
using Fdw.Services.Pipelines;
using Fdw.Services.Pipelines.Abstractions.Runs;
using Fdw.Services.Pipelines.Notifications;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Xunit;
using Fdw.Services.Hosts;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of QueuedRuns.feature: the real <see cref="QueuedPipelineRunner"/> over a mocked tracker, gateway and queue (FDW-6131). They replace the
/// xUnit cases this project held for the runner (FDW-9523), each checking what its case checked.
/// </summary>
[Binding]
internal sealed class QueuedRunSteps
{
    private static readonly Guid Tenant = Guid.Parse("22222222-0000-0000-0000-000000000002");
    private static readonly Guid Opened = Guid.Parse("33333333-0000-0000-0000-000000000003");
    private static readonly Guid PipelineIdentity = Guid.Parse("44444444-0000-0000-0000-000000000004");

    private readonly Mock<IExecutionTracker> _tracker = new();
    private readonly Mock<IEffectiveSettingsProvider> _settings = new() { DefaultValueProvider = global::Fdw.Tests.UnstatedSettingsProvider.Instance };
    private readonly Mock<IDataGateway> _gateway = new();
    private readonly Mock<IDataGatewayProvider> _gateways = new();
    private readonly Mock<IPipelineExecutionQueue> _queue = new();
    private readonly Mock<IPipelineStatusBroadcaster> _broadcaster = new();
    private readonly Mock<IExecutionCompletionSignaler> _signaler = new();
    private readonly List<PipelineExecutionRequest> _enqueued = [];
    private readonly List<IDataCommand> _written = [];
    private readonly GraphPipelineConfiguration _pipeline = new() { Id = PipelineIdentity, Name = "Consolidate", Implementation = "Graph" };
    private Result<Guid>? _started;
    private bool _readAsRefusal;
    private PipelineEnqueueResult? _refusal;

    // The operational connection is one static that many test classes set. The feature is tagged nonparallelizable, and the value the scenario found
    // is given back after it, as StartUnderAGlobalRunSteps does.
    private string? _store;
    private bool _carriesOutRuns = true;

    public QueuedRunSteps()
    {
        _settings.Setup(s => s.Read<int>(SettingDefinitions.MaxPipelineChainDepth, It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<StatedSetting<int>>.Succeeded(StatedSetting<int>.Of(10)));
        var state = new Mock<IExecutionStateType>();
        state.SetupGet(s => s.Name).Returns("Created");
        var item = new Mock<IExecutionItem>();
        item.SetupGet(i => i.Id).Returns(Opened);
        item.SetupGet(i => i.State).Returns(state.Object);
        _tracker
            .Setup(t => t.CreateItem(
                It.IsAny<IExecutionItemType>(), It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<Guid?>(), It.IsAny<DateTimeOffset?>(), It.IsAny<Guid?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IExecutionItem>.Succeeded(item.Object));
        _tracker
            .Setup(t => t.Complete(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result.Succeeded());
        _gateways.Setup(g => g.ByName(It.IsAny<string>())).Returns(_gateway.Object);
        _gateway
            .Setup(g => g.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .Callback<IDataCommand, DataStoreTarget, CancellationToken>((command, _, _) => _written.Add(command))
            .ReturnsAsync(Result<int>.Succeeded(1));
        Accepting(PipelineEnqueueResult.Accepted);
        _broadcaster
            .Setup(b => b.BroadcastStatusChange(It.IsAny<string>(), It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
    }

    [Given("the queued runner's host keeps its runs in the operational store {string}")]
    public void TheHostKeepsItsRunsIn(string store) => SetOperationalConnection(store);

    [Given("the queued runner's host carries out no runs")]
    public void TheHostCarriesOutNoRuns() => _carriesOutRuns = false;

    [Given("the queued runner's host states no operational store")]
    public void TheHostStatesNoOperationalStore() => SetOperationalConnection(null);

    [Given("the queue refuses with {string} because {string}")]
    public void TheQueueRefuses(string queueCode, string reason) => Accepting(new PipelineEnqueueResult(false, queueCode, reason));

    [When("the queued runner starts the pipeline, which no caller opened")]
    public Task StartsUnopened() => Starts(Start(null));

    [When("the queued runner starts the pipeline, which its caller opened")]
    public Task StartsOpened() => Starts(Start(new PipelineStartOpened(Opened, new Dictionary<string, object?>())));

    [When("the queued runner starts the pipeline, which its caller opened with the parameter {string} set to {string}")]
    public Task StartsOpenedWith(string parameter, string value)
        => Starts(Start(new PipelineStartOpened(Opened, new Dictionary<string, object?> { [parameter] = value })));

    [When("the queued runner starts the pipeline for the person {string}, which its caller opened")]
    public Task StartsOpenedForThePerson(string person)
        => Starts(Start(new PipelineStartOpened(Opened, new Dictionary<string, object?>())) with { PersonId = Guid.Parse(person) });

    [When("the queued runner starts the pipeline due at {string}, which no caller opened")]
    public Task StartsUnopenedDueAt(string due)
        => Starts(Start(null) with { DueAt = DateTimeOffset.Parse(due, System.Globalization.CultureInfo.InvariantCulture) });

    [When("the queued runner starts the pipeline due at {string}, which its caller opened")]
    public Task StartsOpenedDueAt(string due)
        => Starts(Start(new PipelineStartOpened(Opened, new Dictionary<string, object?>())) with { DueAt = DateTimeOffset.Parse(due, System.Globalization.CultureInfo.InvariantCulture) });

    [When("the queued runner starts the pipeline for the person {string}, which no caller opened")]
    public Task StartsUnopenedForThePerson(string person) => Starts(Start(null) with { PersonId = Guid.Parse(person) });

    [When("a failure {string} that the queue did not give is read back")]
    public void AFailureIsReadBack(string text)
        => _readAsRefusal = QueuedPipelineRunner.IsQueueRefusal(Failure.From(new GenericMessage(text)), out _refusal);

    [Then("it does not read back as a queue refusal")]
    public void ItDoesNotReadBackAsAQueueRefusal()
    {
        Assert.False(_readAsRefusal);
        Assert.Null(_refusal);
    }

    [Then("the queued start is refused with the code {string}")]
    public void TheStartIsRefusedWith(string code)
    {
        Assert.True(_started.ShouldNotBeNull().IsFailure);
        Assert.Contains(code, _started.ShouldNotBeNull().Messages.Select(message => message.Code));
    }

    [Then("the queued start is refused, its first failure with the code {string}")]
    public void TheStartIsRefusedFirstWith(string code)
    {
        Assert.True(_started.ShouldNotBeNull().IsFailure);
        var first = _started.ShouldNotBeNull().FirstFailureMessage();
        Assert.NotNull(first);
        Assert.Equal(code, first.Code);
    }

    [Then("the refusal reads back as the queue's own, with the code {string} and the reason {string}")]
    public void TheRefusalReadsBackAsTheQueuesOwn(string queueCode, string reason)
    {
        Assert.True(QueuedPipelineRunner.IsQueueRefusal(_started.ShouldNotBeNull().WithoutValue(), out var refusal));
        Assert.Equal(queueCode, refusal!.Code);
        Assert.Equal(reason, refusal.Reason);
    }

    [Then("the queued start succeeds")]
    public void TheStartSucceeds() => Assert.True(_started.ShouldNotBeNull().IsSuccess, _started.ShouldNotBeNull().CurrentMessage);

    [Then("the queued start answers the execution the caller opened")]
    public void TheStartAnswersTheOpenedExecution()
    {
        Assert.True(_started.ShouldNotBeNull().IsSuccess, _started.ShouldNotBeNull().CurrentMessage);
        Assert.Equal(Opened, _started.ShouldNotBeNull().ShouldHaveSucceeded());
    }

    [Then("the queued runner queued nothing")]
    public void QueuedNothing() => Assert.Empty(_enqueued);

    [Then("the queued runner wrote nothing")]
    public void WroteNothing() => Assert.Empty(_written);

    [Then("the queued runner opened no execution")]
    public void OpenedNoExecution()
        => _tracker.Verify(t => t.CreateItem(
            It.IsAny<IExecutionItemType>(), It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<Guid?>(), It.IsAny<DateTimeOffset?>(), It.IsAny<Guid?>(), It.IsAny<string?>(),
            It.IsAny<string?>(), It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<CancellationToken>()), Times.Never);

    [Then("the queued runner recorded no event")]
    public void RecordedNoEvent()
        => _tracker.Verify(t => t.RecordEvent(
            It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<string?>(),
            It.IsAny<CancellationToken>()), Times.Never);

    [Then("the queued runner completed no execution")]
    public void CompletedNoExecution()
        => _tracker.Verify(t => t.Complete(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);

    [Then("the queued runner opened one execution, of the pipeline in its tenant, with no due time, no parent and no correlation, from the source {string}")]
    public void OpenedOneRootExecution(string source)
        => _tracker.Verify(t => t.CreateItem(
            It.IsAny<IExecutionItemType>(), It.IsAny<string>(), Tenant, PipelineIdentity, null, null, null, source,
            It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<CancellationToken>()), Times.Once);

    [Then("the queued runner opened one execution, of the pipeline in its tenant, due at {string}, with no parent and no correlation, from the source {string}")]
    public void OpenedOneRootExecutionDueAt(string due, string source)
    {
        DateTimeOffset? dueAt = DateTimeOffset.Parse(due, System.Globalization.CultureInfo.InvariantCulture);
        _tracker.Verify(t => t.CreateItem(
            It.IsAny<IExecutionItemType>(), It.IsAny<string>(), Tenant, PipelineIdentity, dueAt, null, null, source,
            It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Then("the queued runner queued one request, for the opened execution")]
    public void QueuedOneRequestForTheOpenedExecution() => Assert.Equal(Opened, Assert.Single(_enqueued).ExecutionId);

    [Then("the queued runner queued one request, held until {string}")]
    public void QueuedOneRequestHeldUntil(string due)
        => Assert.Equal(DateTimeOffset.Parse(due, System.Globalization.CultureInfo.InvariantCulture), Assert.Single(_enqueued).HeldUntil);

    [Then("the queued runner queued two requests, neither of them held")]
    public void QueuedTwoRequestsNeitherHeld()
    {
        Assert.Equal(2, _enqueued.Count);
        Assert.All(_enqueued, request => Assert.Null(request.HeldUntil));
    }

    [Then("the queued runner queued one request, for the person {string}")]
    public void QueuedOneRequestForThePerson(string person) => Assert.Equal(Guid.Parse(person), Assert.Single(_enqueued).PersonId);

    [Then("the queued runner queued one request, for the opened execution of the pipeline in its tenant, with the schedule {string}, a timeout of {int} seconds and the parameter {string} set to {string}")]
    public void QueuedOneRequestAsPrepared(string schedule, int timeoutSeconds, string parameter, string value)
    {
        var request = Assert.Single(_enqueued);
        Assert.Equal(Opened, request.ExecutionId);
        Assert.Equal(PipelineIdentity, request.PipelineId);
        Assert.Equal(Tenant, request.TenantId);
        Assert.Equal(schedule, request.ScheduleName);
        Assert.Equal(timeoutSeconds, request.TimeoutSeconds);
        Assert.Equal(value, Assert.IsAssignableFrom<IReadOnlyDictionary<string, object?>>(request.Parameters)[parameter]);
    }

    [Then("the queued runner's run mode is {string}")]
    public void TheRunModeIs(string mode) => Assert.Equal(mode, Sut().RunMode.Name);

    private void SetOperationalConnection(string? store) => _store = store;

    private async Task Starts(PipelineStart start) => _started = await Sut().Start(start, _pipeline, TestContext.Current.CancellationToken);

    private void Accepting(PipelineEnqueueResult answer)
        => _queue
            .Setup(q => q.Enqueue(It.IsAny<PipelineExecutionRequest>(), It.IsAny<CancellationToken>()))
            .Callback<PipelineExecutionRequest, CancellationToken>((request, _) => _enqueued.Add(request))
            .Returns(new ValueTask<PipelineEnqueueResult>(answer));

    private QueuedPipelineRunner Sut() => new(
        _tracker.Object, _gateways.Object, _queue.Object, new PipelineRunScheduler(TimeProvider.System), _broadcaster.Object, TestRunOrigins.Create(), _settings.Object,
        new HostPipelineRuns("Reference.Etl", _store, carriesOutRuns: _carriesOutRuns, takesQueuedRuns: true), _signaler.Object, NullLogger<QueuedPipelineRunner>.Instance);

    private static PipelineStart Start(PipelineStartOpened? opened) => new()
    {
        PipelineId = PipelineIdentity,
        TriggerSource = "Api",
        TenantId = Tenant,
        RunRoles = ["etl-runner"],
        Parameters = [],
        ScheduleName = "Nightly",
        TimeoutSeconds = 600,
        AwaitCompletion = false,
        Opened = opened
    };
}
