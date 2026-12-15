using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Results;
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
/// </remarks>
public sealed class ExecutionFlowReporter : IFlowReporter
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
    private readonly ILogger _logger;

    // A step's id as the run made it, which is the Id of its execution, and that execution as this writer holds it (null when it could not be written).
    // Why no lock: the buffered writer makes one call at a time.
    private readonly Dictionary<Guid, HeldExecutionItem?> _written = [];

    // The run's own execution, held by the first step under it.
    private HeldExecutionItem? _run;

    /// <summary>Initializes a new instance of the <see cref="ExecutionFlowReporter"/> class.</summary>
    /// <param name="tracker">Writes the executions.</param>
    /// <param name="runId">The execution the run is tracked as; the stages of its top-level steps are its children.</param>
    /// <param name="tenantId">The tenant of the run.</param>
    /// <param name="logger">The logger.</param>
    public ExecutionFlowReporter(IExecutionTracker tracker, Guid runId, Guid? tenantId, ILogger? logger = null)
    {
        _tracker = tracker;
        _runId = runId;
        _tenantId = tenantId;
        _logger = logger ?? NullLogger.Instance;
    }

    /// <inheritdoc />
    /// <remarks>The step's execution is created Running under its parent's (the run's when it has none), in one write, with the id the run made.</remarks>
    public async Task StepStarting(Guid step, string stepName, Guid? parent, CancellationToken cancellationToken = default)
    {
        var under = parent is { } stated ? WrittenAs(stepName, stated) : await HeldRun(stepName, cancellationToken).ConfigureAwait(false);
        if (under is null)
        {
            _written[step] = null;
            return;
        }

        var created = await _tracker
            .CreateItem(new ExecutionItemStart(step, ExecutionItemTypes.Stage, stepName, ExecutionStateTypes.Running) { TenantId = _tenantId, Actor = "Flow" }, under, cancellationToken)
            .ConfigureAwait(false);
        if (created.IsFailure || created.Value is not { } item)
        {
            _written[step] = null;
            GraphLog.ReportNotWritten(_logger, stepName, created.CurrentMessage);
            return;
        }

        _written[step] = item;
    }

    /// <inheritdoc />
    public async Task StepFinished(Guid stage, IGenericResult outcome, DateTimeOffset endedAt, CancellationToken cancellationToken = default)
    {
        if (WrittenAs(stage.ToString(), stage) is not { } item)
        {
            return;
        }

        var succeeded = outcome.IsSuccess;
        Keep(
            stage,
            stage.ToString(),
            await _tracker
                .Close(item, succeeded ? ExecutionStateTypes.Completed : ExecutionStateTypes.Failed, endedAt, succeeded ? "Completed" : "Failed", outcome.CurrentMessage, cancellationToken)
                .ConfigureAwait(false));
    }

    /// <inheritdoc />
    public async Task StepCancelled(Guid stage, DateTimeOffset endedAt, CancellationToken cancellationToken = default)
    {
        if (WrittenAs(stage.ToString(), stage) is not { } item)
        {
            return;
        }

        // Why Cancelled and not Failed: a cancelled step did not fail (FDW-3784).
        // Why None and not the caller's token: the record says the step was cancelled, and the run's cancelled token would refuse the very write that records it.
        Keep(stage, stage.ToString(), await _tracker.Close(item, ExecutionStateTypes.Cancelled, endedAt, "Cancelled", "The run was cancelled", CancellationToken.None).ConfigureAwait(false));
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
        if (WrittenAs(subject, stage) is not { } item)
        {
            return;
        }

        Keep(stage, subject, await _tracker.RecordEvents(item, entries, cancellationToken).ConfigureAwait(false));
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
        if (run.IsFailure || run.Value is not { } holding)
        {
            GraphLog.ReportNotWritten(_logger, stepName, run.CurrentMessage);
            return null;
        }

        _run = holding;
        return holding;
    }

    // Keeps the execution a write answered as the one the step's next write starts from; a write that failed is logged and the execution is kept as it was.
    private void Keep(Guid stage, string subject, IGenericResult<HeldExecutionItem> written)
    {
        if (written.IsFailure || written.Value is not { } item)
        {
            GraphLog.ReportNotWritten(_logger, subject, written.CurrentMessage);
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

        GraphLog.ReportUnderUnwritten(_logger, subject);
        return null;
    }
}
