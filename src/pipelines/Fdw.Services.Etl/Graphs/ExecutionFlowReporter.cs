using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Results;
using Fdw.Services.Buffering;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Graphs.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Graphs;

/// <summary>
/// Records how the steps of a tracked run went as child executions of the run (FDW-1602): one stage record for each stage number of a level
/// (FDW-2060), one for each action or loop and one for each round of a loop, and for a stage one event for each component and one for each link.
/// </summary>
/// <remarks>
/// <para>
/// A stage is an execution of type Stage named for what it is: a stage number ("Stage 1", "No stage"), a round of a loop ("Round 2") or an action
/// or loop by its component's name, under the run (or under the record of the step it runs in: an action's under its stage's). It goes
/// Running when it starts and Completed or Failed when it ends. A stage of a data flow carries the events
/// <see cref="ComponentEvent"/> (data: <c>component</c>, <c>startedAt</c>, <c>endedAt</c>, <c>succeeded</c>, <c>rowsOut</c>) and
/// <see cref="LinkEvent"/> (data: <c>from</c>, <c>fromOutput</c>, <c>to</c>, <c>toInput</c>, <c>rows</c>, <c>batches</c>), read with the
/// execution endpoints <c>/executions/{id}/children</c> and <c>/executions/{id}/events</c>.
/// </para>
/// <para>
/// A record that cannot be written is logged and the run goes on: the report observes the run, it is not part of it.
/// </para>
/// <para>
/// It is the inner writer of a run's <see cref="BufferedFlowReporter"/> (FDW-9639), which calls it one record at a time, in the order the run reported
/// them, while the next steps run; it writes each record straight to the tracker. A step's id is made by the run and kept by the tracker as the Id of the
/// execution it writes for the step. A record under a step whose own record was not written is not written either, and is logged. A step's start carries the
/// time it was written, a little after the step started; its end carries the time the run stated the step ended (FDW-9639), however late it is written.
/// </para>
/// <para>
/// Each report is one write of the tracker (FDW-9639): the writer holds the run's execution once, a step's start creates its execution already Running, its
/// end closes it, and a flow's events are recorded in one batch. A held execution is not read again for the next write.
/// </para>
/// <para>
/// When the run's writer gives it the records that wait in one pass (<see cref="IHoldingBufferedWriter"/>), it writes them in one write of the tracker
/// (<see cref="IExecutionTracker.Write"/>): a step that starts and ends in the pass is written once, already ended. A record never waits for a later one: the
/// pass holds only what was already reported. Records of a step that come after its end start a new write, so a step's events keep their order around its
/// end. A pass the tracker refuses whole is written one record at a time, as outside a pass, so each record is written or logged as it would have been.
/// </para>
/// </remarks>
public sealed class ExecutionFlowReporter : IFlowReporter, IHoldingBufferedWriter
{
    /// <summary>The event type of a component that finished, one for each component of a data flow.</summary>
    public const string ComponentEvent = "component.finished";

    /// <summary>The event type of a link, one for each link of a data flow.</summary>
    public const string LinkEvent = "link.finished";

    /// <summary>The event type of the rows one error output carried (FDW-1720).</summary>
    public const string RejectedRowsEvent = "rows.rejected";

    /// <summary>The type of the event that records what a stage of a flow moved as a whole (FDW-3381): rows read, rows written, rows rejected and bytes moved. The run time of a stage is on its record.</summary>
    public const string TotalsEvent = "flow.totals";

    /// <summary>The type of the event that records what a load destination has committed to its target so far (FDW-3785): the rows, whether the target was emptied, whether the load holds its rows to the end.</summary>
    public const string DestinationCommittedEvent = "destination.committed";

    private readonly IExecutionTracker _tracker;
    private readonly Guid _runId;
    private readonly Guid? _tenantId;
    private readonly ILogger<GraphPipeline> _logger;

    // A step's id as the run made it, which is the Id of its execution, and that execution as this writer holds it (null when it could not be written).
    // Why no lock: the buffered writer makes one call at a time.
    private readonly Dictionary<Guid, HeldExecutionItem?> _written = [];

    // The run's own execution, held by the first step under it.
    private HeldExecutionItem? _run;

    // The writes of the pass, one for each step in the order of its first record, and where each step's is; empty outside a pass.
    private readonly List<ExecutionItemWrite> _held = [];
    private readonly Dictionary<Guid, int> _heldAt = [];
    private bool _holding;

    /// <summary>Initializes a new instance of the <see cref="ExecutionFlowReporter"/> class.</summary>
    /// <param name="tracker">Writes the executions.</param>
    /// <param name="runId">The execution the run is tracked as; the stages of its top-level steps are its children.</param>
    /// <param name="tenantId">The tenant of the run.</param>
    /// <param name="logger">The logger.</param>
    public ExecutionFlowReporter(IExecutionTracker tracker, Guid runId, Guid? tenantId, ILogger<GraphPipeline>? logger = null)
    {
        _tracker = tracker;
        _runId = runId;
        _tenantId = tenantId;
        _logger = logger ?? NullLogger<GraphPipeline>.Instance;
    }

    /// <inheritdoc />
    /// <remarks>The step's execution is created Running under its parent's (the run's when it has none), in one write, with the id the run made.</remarks>
    public async Task StepStarting(Guid step, string stepName, Guid? parent, CancellationToken cancellationToken = default)
    {
        if (_holding)
        {
            await HoldStart(step, stepName, parent, cancellationToken).ConfigureAwait(false);
            return;
        }

        var under = parent is { } stated ? WrittenAs(stepName, stated) : await HeldRun(stepName, cancellationToken).ConfigureAwait(false);
        if (under is null)
        {
            _written[step] = null;
            return;
        }

        var created = await _tracker
            .CreateItem(new ExecutionItemStart(step, ExecutionItemTypes.Stage, stepName, ExecutionStateTypes.Running) { TenantId = _tenantId, Actor = "Flow" }, under, cancellationToken)
            .ConfigureAwait(false);
        if (!created.HasSucceeded(out var createdValue) || createdValue is not { } item)
        {
            _written[step] = null;
            // The step runs whether or not its record is written.
            created.PassUp().LogAndEnd(reason => GraphLog<GraphPipeline>.ReportNotWritten(_logger, stepName, reason.Message));
            return;
        }

        _written[step] = item;
    }

    /// <inheritdoc />
    public Task StepFinished(Guid stage, Result outcome, DateTimeOffset endedAt, CancellationToken cancellationToken = default)
    {
        var succeeded = outcome.IsSuccess;
        return End(
            stage,
            new ExecutionItemEnd(succeeded ? ExecutionStateTypes.Completed : ExecutionStateTypes.Failed, endedAt, succeeded ? "Completed" : "Failed", succeeded ? outcome.CurrentMessage : FailureRecordText.Of(outcome)),
            cancellationToken);
    }

    /// <inheritdoc />
    // Why Cancelled and not Failed: a cancelled step did not fail (FDW-3784).
    [RunsToCompletion("The record says the step was cancelled; the cancelled token would refuse the write that records it.")]
    public Task StepCancelled(Guid stage, DateTimeOffset endedAt, CancellationToken cancellationToken = default)
        => End(stage, new ExecutionItemEnd(ExecutionStateTypes.Cancelled, endedAt, "Cancelled", "The run was cancelled"), CancellationToken.None);

    /// <inheritdoc />
    public void HoldWrites() => _holding = true;

    /// <inheritdoc />
    public Task WriteHeld()
    {
        _holding = false;
        return WriteHeldNow();
    }

    /// <inheritdoc />
    /// <remarks>
    /// The events are recorded in one batch, in this order: the components by when they started, the rejected rows, the links, and the totals.
    /// </remarks>
    public Task FlowFinished(Guid stage, FlowRunReport report, CancellationToken cancellationToken = default)
        => Record(
            stage,
            stage.ToString(),
            [.. ComponentEntries(report), .. RejectionEntries(report), .. LinkEntries(report), new(TotalsEvent, "What the stage moved", FlowFigures.Totals(report), null)],
            cancellationToken);

    /// <inheritdoc />
    /// <remarks>
    /// One event for each report, written as it happens and not at the end of the stage: a run that is stopped or lost never reaches the end, and the committed rows are the figure
    /// that run most needs. The figure is the total so far, so the latest event is the whole answer.
    /// </remarks>
    public Task DestinationCommitted(Guid stage, DestinationCommit commit, CancellationToken cancellationToken = default)
    {
        var message = $"Destination '{commit.Destination}' has committed {commit.RowsCommitted} row(s)";
        return Record(stage, message, [new ExecutionEventEntry(DestinationCommittedEvent, message, new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["destination"] = commit.Destination,
            ["rowsCommitted"] = commit.RowsCommitted,
            ["targetEmptied"] = commit.TargetEmptied,
            ["wholeSet"] = commit.WholeSet,
            ["repeatsToSameResult"] = commit.RepeatsToSameResult,
            ["unmatchedKeys"] = commit.UnmatchedKeys,
            ["unmatchedSample"] = commit.UnmatchedSample,
        }, null)], cancellationToken);
    }

    // One event for each component of the flow, by when it started.
    private static IEnumerable<ExecutionEventEntry> ComponentEntries(FlowRunReport report)
    {
        foreach (var component in report.Components.OrderBy(c => c.StartedAt).ThenBy(c => c.Name, StringComparer.Ordinal))
        {
            var figures = FlowFigures.Of(report, component.Name);
            var failed = string.Equals(component.Name, report.FailedComponent, StringComparison.OrdinalIgnoreCase);
            var data = new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["component"] = component.Name,
                ["startedAt"] = component.StartedAt.ToString("o", System.Globalization.CultureInfo.InvariantCulture),
                ["endedAt"] = component.EndedAt.ToString("o", System.Globalization.CultureInfo.InvariantCulture),
                ["succeeded"] = component.Succeeded,
                ["failed"] = failed,

                // Why a component that neither succeeded nor failed is cancelled: the run was stopped (by the caller, or by another component's failure) while it ran or waited.
                ["cancelled"] = !component.Succeeded && !failed,
                ["rowsIn"] = figures.RowsIn,
                ["rowsOut"] = figures.RowsOut,
                ["bytesOut"] = figures.BytesOut,
                ["rejected"] = figures.Rejected,
            };

            // Why the stage only when there is one: a component with none has no number, and "absent" is what the record says (FDW-2060).
            if (component.Stage > 0)
            {
                data["stage"] = component.Stage;
            }

            yield return new ExecutionEventEntry(ComponentEvent, $"Component '{component.Name}' finished", data, null);
        }
    }

    // Why one event for each error output: it says how many rows left through the output and the reasons they gave, so a person sees what was
    // rejected and why. It holds no row: a row can hold a private value, and a pipeline that wants its rejects writes them to a destination.
    // A report that rejected nothing has nothing to record.
    private static IEnumerable<ExecutionEventEntry> RejectionEntries(FlowRunReport report)
        => (report.Rejections ?? []).Select(rejection => new ExecutionEventEntry(
            RejectedRowsEvent,
            $"Component '{rejection.Component}' rejected {rejection.Count} row(s) through '{rejection.Output}'",
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["component"] = rejection.Component,
                ["output"] = rejection.Output,
                ["count"] = rejection.Count,
                ["reasons"] = rejection.Reasons.Select(reason => new Dictionary<string, object?>(StringComparer.Ordinal) { ["reason"] = reason.Reason, ["count"] = reason.Count }).ToList(),
            },
            null));

    // One event for each link of the flow.
    private static IEnumerable<ExecutionEventEntry> LinkEntries(FlowRunReport report)
        => report.Links.Select(count => new ExecutionEventEntry(
            LinkEvent,
            $"{count.Link.FromComponent}.{count.Link.FromOutput} to {count.Link.ToComponent}.{count.Link.ToInput}",
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["from"] = count.Link.FromComponent,
                ["fromOutput"] = count.Link.FromOutput,
                ["to"] = count.Link.ToComponent,
                ["toInput"] = count.Link.ToInput,
                ["rows"] = count.Rows,
                ["batches"] = count.Batches,
                ["bytes"] = count.Bytes,
            },
            null));

    // One write of a batch of events on a step's execution: one record, written by the tracker in one insert.
    private async Task Record(Guid stage, string subject, IReadOnlyList<ExecutionEventEntry> entries, CancellationToken cancellationToken = default)
    {
        if (_holding)
        {
            if (await HeldWrite(stage, subject).ConfigureAwait(false) is { } at)
                _held[at] = _held[at] with { Events = [.. _held[at].Events, .. entries] };

            return;
        }

        if (WrittenAs(subject, stage) is not { } item)
        {
            return;
        }

        Keep(stage, subject, await _tracker.RecordEvents(item, entries, cancellationToken).ConfigureAwait(false));
    }

    // The end of a step's execution: held with the pass's other records, or one write of the tracker.
    private async Task End(Guid stage, ExecutionItemEnd end, CancellationToken cancellationToken)
    {
        if (_holding)
        {
            if (await HeldWrite(stage, stage.ToString()).ConfigureAwait(false) is { } at)
                _held[at] = _held[at] with { End = end };

            return;
        }

        if (WrittenAs(stage.ToString(), stage) is not { } item)
        {
            return;
        }

        Keep(stage, stage.ToString(), await _tracker.Close(item, end.FinalState, end.CompletedAt, end.ResultCode, end.ResultMessage, cancellationToken).ConfigureAwait(false));
    }

    // A step's start, held with the pass: under a step the pass starts, under a written one, or under the run. Its start time is the time it is reported here,
    // the time the write of it outside a pass would have taken.
    private async Task HoldStart(Guid step, string stepName, Guid? parent, CancellationToken cancellationToken)
    {
        var start = new ExecutionItemStart(step, ExecutionItemTypes.Stage, stepName, ExecutionStateTypes.Running) { TenantId = _tenantId, Actor = "Flow", StartedAt = DateTimeOffset.UtcNow };
        ExecutionItemWrite? write;
        if (parent is { } stated && _heldAt.TryGetValue(stated, out var at) && _held[at].Start is not null)
        {
            write = ExecutionItemWrite.StartingUnder(start, stated);
        }
        else
        {
            var under = parent is { } named ? WrittenAs(stepName, named) : await HeldRun(stepName, cancellationToken).ConfigureAwait(false);
            write = under is null ? null : ExecutionItemWrite.Starting(start, under);
        }

        if (write is null)
        {
            _written[step] = null;
            return;
        }

        _heldAt[step] = _held.Count;
        _held.Add(write);
    }

    // Where the pass holds the write of a step's record: the step's own write, or a new one for a step already written. A record after the step's end in the
    // pass writes what the pass holds first. None for a step that was not written, which is logged.
    [RunsToCompletion("The record is of work already done; a stop would leave it missing.")]
    private async Task<int?> HeldWrite(Guid stage, string subject)
    {
        if (_heldAt.TryGetValue(stage, out var at))
        {
            if (_held[at].End is null)
                return at;

            await WriteHeldNow().ConfigureAwait(false);
        }

        if (WrittenAs(subject, stage) is not { } item)
            return null;

        _heldAt[stage] = _held.Count;
        _held.Add(ExecutionItemWrite.Changing(item));
        return _heldAt[stage];
    }

    // What the pass holds, in one write of the tracker; a write the tracker refuses is written one record at a time.
    [RunsToCompletion("The records are of steps that already ran; a stop would leave them missing.")]
    private async Task WriteHeldNow()
    {
        if (_held.Count == 0)
            return;

        List<ExecutionItemWrite> writes = [.. _held];
        _held.Clear();
        _heldAt.Clear();
        var written = await _tracker.Write(writes, CancellationToken.None).ConfigureAwait(false);
        if (written.HasSucceeded(out var writtenValue) && writtenValue is { } items)
        {
            for (var index = 0; index < writes.Count; index++)
                _written[writes[index].Id] = items[index];

            return;
        }

        // The records are written one at a time instead.
        written.PassUp().LogAndEnd(reason => GraphLog<GraphPipeline>.ReportsWrittenOneByOne(_logger, writes.Count, reason.Message));
        foreach (var write in writes)
            await WriteOne(write).ConfigureAwait(false);
    }

    // One write of a pass as the records outside a pass write it: the start, the events, the end, each its own write of the tracker.
    [RunsToCompletion("The record is of work already done; a stop would leave it missing.")]
    private async Task WriteOne(ExecutionItemWrite write)
    {
        if (write.Start is { } start && !await Started(write, start).ConfigureAwait(false))
            return;

        // Why by its id: a refused create was already logged by the step's name; an event or an end is named by the record, as outside a pass.
        var subject = write.Id.ToString();
        if (write.Events.Count > 0 && _written.GetValueOrDefault(write.Id) is { } recorded)
            Keep(write.Id, subject, await _tracker.RecordEvents(recorded, write.Events, CancellationToken.None).ConfigureAwait(false));

        if (write.End is { } end && _written.GetValueOrDefault(write.Id) is { } ended)
            Keep(write.Id, subject, await _tracker.Close(ended, end.FinalState, end.CompletedAt, end.ResultCode, end.ResultMessage, CancellationToken.None).ConfigureAwait(false));
    }

    [RunsToCompletion("The record is of work already done; a stop would leave it missing.")]
    private async Task<bool> Started(ExecutionItemWrite write, ExecutionItemStart start)
    {
        var parent = write.Parent;
        if (write.ParentInBatch is { } inBatch)
            parent = WrittenAs(start.Name, inBatch);

        if (parent is null)
        {
            _written[start.Id] = null;
            return false;
        }

        var created = await _tracker.CreateItem(start, parent, CancellationToken.None).ConfigureAwait(false);
        if (!created.HasSucceeded(out var createdValue) || createdValue is not { } item)
        {
            _written[start.Id] = null;
            // The step runs whether or not its record is written.
            created.PassUp().LogAndEnd(reason => GraphLog<GraphPipeline>.ReportNotWritten(_logger, start.Name, reason.Message));
            return false;
        }

        _written[start.Id] = item;
        return true;
    }

    // The run's execution, held once by the first step under it: a step's execution is created under it without reading it again. A run that could not be
    // held is logged, and the step under it is not written; the next step tries again.
    private async Task<HeldExecutionItem?> HeldRun(string stepName, CancellationToken cancellationToken)
    {
        if (_run is { } held)
        {
            return held;
        }

        var run = await _tracker.Hold(_runId, cancellationToken).ConfigureAwait(false);
        if (!run.HasSucceeded(out var runValue) || runValue is not { } holding)
        {
            // The step runs whether or not its record is written; the next step holds the run again.
            run.PassUp().LogAndEnd(reason => GraphLog<GraphPipeline>.ReportNotWritten(_logger, stepName, reason.Message));
            return null;
        }

        _run = holding;
        return holding;
    }

    // Keeps the execution a write answered as the one the step's next write starts from; a write that failed is logged and the execution is kept as it was.
    private void Keep(Guid stage, string subject, Result<HeldExecutionItem> written)
    {
        if (!written.HasSucceeded(out var writtenValue) || writtenValue is not { } item)
        {
            GraphLog<GraphPipeline>.ReportNotWritten(_logger, subject, written.CurrentMessage);
            return;
        }

        _written[stage] = item;
    }

    // The execution written for a step's id, as this writer holds it; none when it was not written (or never started), which is logged, as what belongs to it
    // is not written either.
    private HeldExecutionItem? WrittenAs(string subject, Guid record)
    {
        if (_written.GetValueOrDefault(record) is { } item)
        {
            return item;
        }

        GraphLog<GraphPipeline>.ReportUnderUnwritten(_logger, subject);
        return null;
    }
}
