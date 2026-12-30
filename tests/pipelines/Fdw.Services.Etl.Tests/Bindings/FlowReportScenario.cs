using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Results;
using Fdw.Services.Buffering;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Graphs;
using Moq;
using Xunit;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The state the steps of ExecutionFlowReports.feature share: the run's generated <see cref="BufferedFlowReporter"/> over the real
/// <see cref="ExecutionFlowReporter"/> of one run in one tenant, over a mocked tracker that holds the run and opens each stage it is asked for; the report a
/// scenario builds, every stage the reporter opened and closed, every event it recorded and every line the writer and the reporter logged (FDW-1602,
/// FDW-9639). The writer writes in the background, so a step that asserts what was written first awaits the writer's seam for it (<see cref="Settled"/>).
/// </summary>
internal sealed class FlowReportScenario : IDisposable
{
    /// <summary>The run the reporter reports.</summary>
    public static readonly Guid Run = Guid.Parse("11111111-1111-1111-1111-111111111111");

    /// <summary>The id of a step that never started.</summary>
    public static readonly Guid Unknown = Guid.Parse("22222222-2222-2222-2222-222222222222");

    /// <summary>The tenant of the run.</summary>
    public static readonly Guid Tenant = Guid.Parse("33333333-3333-3333-3333-333333333333");

    /// <summary>The moment the flow's components are timed from.</summary>
    public static readonly DateTimeOffset FlowStart = new(2026, 11, 4, 12, 0, 0, TimeSpan.Zero);

    private readonly TaskCompletionSource _letGo = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _firstHeld = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private BufferedFlowReporter? _writer;
    private Guid? _stageRecord;

    /// <summary>
    /// Initializes a new instance of the <see cref="FlowReportScenario"/> class: every call of the tracker succeeds, each stage keeps the id the reporter
    /// gave it, and each stage opened, stage closed and event recorded is kept.
    /// </summary>
    public FlowReportScenario()
    {
        Tracker
            .Setup(t => t.Hold(Run, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Result<HeldExecutionItem>.Succeeded(Held(Run, ExecutionItemTypes.Job, ExecutionStateTypes.Running, null)));
        Tracker
            .Setup(t => t.CreateItem(It.IsAny<ExecutionItemStart>(), It.IsAny<HeldExecutionItem?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ExecutionItemStart start, HeldExecutionItem? parent, CancellationToken _) =>
            {
                Opened.Add(new OpenedFlowStage(start, parent));
                return Result<HeldExecutionItem>.Succeeded(Held(start.Id, start.ItemType, start.StartingState, 3));
            });
        Tracker
            .Setup(t => t.Close(It.IsAny<HeldExecutionItem>(), It.IsAny<IExecutionStateType>(), It.IsAny<DateTimeOffset>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((HeldExecutionItem item, IExecutionStateType state, DateTimeOffset completedAt, string? code, string? text, CancellationToken _) =>
            {
                Closed.Add(new ClosedFlowStage(item.Item.Id, state, completedAt, code, text));
                return Result<HeldExecutionItem>.Succeeded(Held(item.Item.Id, item.Item.ItemType, state, item.NextSequence + 1));
            });
        Tracker
            .Setup(t => t.RecordEvents(It.IsAny<HeldExecutionItem>(), It.IsAny<IReadOnlyList<ExecutionEventEntry>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((HeldExecutionItem item, IReadOnlyList<ExecutionEventEntry> entries, CancellationToken _) => Recorded(item, entries));
        Tracker
            .Setup(t => t.Write(It.IsAny<IReadOnlyList<ExecutionItemWrite>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<ExecutionItemWrite> writes, CancellationToken _) => WrittenTogether(writes));
    }

    /// <summary>Gets the tracker the reporter opens, closes and records on.</summary>
    public Mock<IExecutionTracker> Tracker { get; } = new();

    /// <summary>Gets every event the reporter recorded, in order.</summary>
    public List<RecordedFlowEvent> Events { get; } = [];

    /// <summary>Gets how many events each batch the reporter recorded held, in order.</summary>
    public List<int> Batches { get; } = [];

    /// <summary>Gets how many records each write of several the reporter made held (<see cref="IExecutionTracker.Write"/>), in order.</summary>
    public List<int> Together { get; } = [];

    /// <summary>Gets the id the run made for each step it started, by the step's name.</summary>
    public Dictionary<string, Guid> Named { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets every stage the reporter asked the tracker to create, in order.</summary>
    public List<OpenedFlowStage> Opened { get; } = [];

    /// <summary>Gets every stage the reporter asked the tracker to close, in order.</summary>
    public List<ClosedFlowStage> Closed { get; } = [];

    /// <summary>Gets the record of "the stage" once it has started, which is the Id of its execution; none before.</summary>
    public Guid? Stage => _stageRecord;

    /// <summary>Gets every line the writer and the reporter logged.</summary>
    public FlowReportLog Log { get; } = new();

    /// <summary>Gets the links of the flow's report.</summary>
    public List<FlowLinkCount> Links { get; } = [];

    /// <summary>Gets the components of the flow's report.</summary>
    public List<FlowComponentReport> Components { get; } = [];

    /// <summary>Gets the reports a step made without waiting for them.</summary>
    public List<Task> Reports { get; } = [];

    /// <summary>Gets or sets the links arriving from earlier stages, or none when the report states none.</summary>
    public List<FlowLinkCount>? Arriving { get; set; }

    /// <summary>Gets or sets the rows the flow's error outputs rejected, or none when the report states none.</summary>
    public List<FlowRejection>? Rejections { get; set; }

    /// <summary>Gets or sets the component that caused the flow to fail, or none.</summary>
    public string? FailedComponent { get; set; }

    /// <summary>Gets or sets how long the flow ran.</summary>
    public TimeSpan Elapsed { get; set; }

    /// <summary>Gets or sets the id the run made for the last step it started, or none.</summary>
    public Guid? StepStage { get; set; }

    /// <summary>Gets or sets how many records the run's queue holds; set it before the reporter is first used.</summary>
    public int QueueCapacity { get; set; } = 100;

    /// <summary>Gets or sets what a report into the run's full queue does; set it before the reporter is first used.</summary>
    public IFullQueueRule FullQueueRule { get; set; } = FullQueueRules.Wait;

    /// <summary>Gets or sets how long the end of the run waits for its records; set it before the reporter is first used.</summary>
    public TimeSpan DrainLimit { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Gets the run's generated writer over the reporter of the run in its tenant: one for the scenario.</summary>
    public BufferedFlowReporter Writer
        => _writer ??= new(new ExecutionFlowReporter(Tracker.Object, Run, Tenant, Log.ForOwner<GraphPipeline>()), new BufferedWriterOptions(FullQueueRule, QueueCapacity, DrainLimit), Log.ForOwner<BufferedFlowReporter>());

    /// <summary>Gets the reporter as the run's steps see it: the generated writer.</summary>
    public IFlowReporter Reporter => Writer;

    /// <summary>Gets a task that completes when the tracker first holds a batch of events.</summary>
    public Task FirstHeld => _firstHeld.Task;

    /// <summary>Gets the flow's report as the scenario built it.</summary>
    public FlowRunReport Report => new(Links, Elapsed, Components, FailedComponent, Rejections, Arriving);

    /// <summary>
    /// Gets the record of "the stage": a step "work" started at the top of the run, once, and written before the scenario goes on; the tracker keeps the id the
    /// run made as the stage's Id.
    /// </summary>
    /// <returns>The id the run made for it.</returns>
    public async Task<Guid> StageRecord()
    {
        if (_stageRecord is { } started)
        {
            return started;
        }

        _stageRecord = await Start("work", null);
        await Writer.Flushed(TestContext.Current.CancellationToken);
        return _stageRecord.Value;
    }

    /// <summary>Starts a step as the run does: it makes the step's id and reports the start under it.</summary>
    /// <param name="step">The step's name.</param>
    /// <param name="parent">The step it runs in; none at the top of the run.</param>
    /// <returns>The id the run made for the step.</returns>
    public async Task<Guid> Start(string step, Guid? parent)
    {
        var id = Guid.CreateVersion7();
        Named[step] = id;
        await Reporter.StepStarting(id, step, parent, TestContext.Current.CancellationToken);
        return id;
    }

    /// <summary>
    /// Makes the tracker hold each batch of events it is asked to record, and each write of several records, until <see cref="LetEventsGo"/>.
    /// </summary>
    public void HoldEvents()
    {
        Tracker
            .Setup(t => t.RecordEvents(It.IsAny<HeldExecutionItem>(), It.IsAny<IReadOnlyList<ExecutionEventEntry>>(), It.IsAny<CancellationToken>()))
            .Returns<HeldExecutionItem, IReadOnlyList<ExecutionEventEntry>, CancellationToken>(HeldBatch);
        Tracker
            .Setup(t => t.Write(It.IsAny<IReadOnlyList<ExecutionItemWrite>>(), It.IsAny<CancellationToken>()))
            .Returns<IReadOnlyList<ExecutionItemWrite>, CancellationToken>(HeldTogether);
    }

    /// <summary>Lets the events the tracker holds be recorded, and waits for the reports that waited for room.</summary>
    /// <returns>A task that completes when every report a step made without waiting has been queued.</returns>
    public Task LetEventsGo()
    {
        _letGo.TrySetResult();
        return Task.WhenAll(Reports);
    }

    /// <summary>
    /// Waits, through the writer's seam, until every record reported before is written; the tracker no longer holds events. The writer stays open.
    /// </summary>
    /// <returns>A task that completes when those records are written.</returns>
    public async Task Settled()
    {
        if (_writer is not { } writer)
        {
            return;
        }

        await LetEventsGo();
        await writer.Flushed(TestContext.Current.CancellationToken);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _letGo.TrySetResult();
        _writer?.Dispose();
    }

    // An execution as the tracker hands it back: the id, type and state the reporter's write left it in, in the run's tenant.
    private static HeldExecutionItem Held(Guid id, IExecutionItemType type, IExecutionStateType state, int? nextSequence)
    {
        var item = new Mock<IExecutionItem>();
        item.SetupGet(i => i.Id).Returns(id);
        item.SetupGet(i => i.ItemType).Returns(type);
        item.SetupGet(i => i.State).Returns(state);
        return new HeldExecutionItem(item.Object, Tenant, nextSequence);
    }

    // A write of several records, kept as its creates, event batches and closes would be, one after another, in the order of the writes.
    private Result<IReadOnlyList<HeldExecutionItem>> WrittenTogether(IReadOnlyList<ExecutionItemWrite> writes)
    {
        Together.Add(writes.Count);
        Dictionary<Guid, HeldExecutionItem> written = [];
        foreach (var write in writes)
        {
            var item = write.Item;
            if (write.Start is { } start)
            {
                Opened.Add(new OpenedFlowStage(start, write.Parent ?? written[write.ParentInBatch!.Value]));
                item = Held(start.Id, start.ItemType, start.StartingState, 3);
            }

            if (write.Events.Count > 0)
                _ = Recorded(item!, write.Events);

            if (write.End is { } end)
            {
                Closed.Add(new ClosedFlowStage(write.Id, end.FinalState, end.CompletedAt, end.ResultCode, end.ResultMessage));
                item = Held(write.Id, item!.Item.ItemType, end.FinalState, item.NextSequence + 1);
            }

            written[write.Id] = item!;
        }

        return Result<IReadOnlyList<HeldExecutionItem>>.Succeeded([.. writes.Select(write => written[write.Id])]);
    }

    private Result<HeldExecutionItem> Recorded(HeldExecutionItem item, IReadOnlyList<ExecutionEventEntry> entries)
    {
        Events.AddRange(entries.Select(entry => new RecordedFlowEvent(item.Item.Id, entry.EventType, entry.Message, entry.Data)));
        Batches.Add(entries.Count);
        return Result<HeldExecutionItem>.Succeeded(item);
    }

    private async Task<Result<IReadOnlyList<HeldExecutionItem>>> HeldTogether(IReadOnlyList<ExecutionItemWrite> writes, CancellationToken cancellationToken)
    {
        _firstHeld.TrySetResult();
        await _letGo.Task.WaitAsync(cancellationToken);
        return WrittenTogether(writes);
    }

    private async Task<Result<HeldExecutionItem>> HeldBatch(HeldExecutionItem item, IReadOnlyList<ExecutionEventEntry> entries, CancellationToken cancellationToken)
    {
        _firstHeld.TrySetResult();
        await _letGo.Task.WaitAsync(cancellationToken);
        return Recorded(item, entries);
    }
}
