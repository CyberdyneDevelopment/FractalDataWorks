using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Flow;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Flow;

/// <summary>
/// The records of the stages of one level of a pipeline run (FDW-2060): one record for each stage number that holds a component, opened when the
/// stage starts and completed with the events of its components when the stage ends (FDW-9639). The components that have no stage are the stage
/// "No stage", which runs first.
/// </summary>
/// <remarks>
/// <para>
/// A record is named only by what it is: the number of the stage. An action or a loop in the stage is recorded under its stage's record, and
/// the level's records are children of the step the level runs in (the run itself, or a round of a loop).
/// </para>
/// <para>
/// A stage's record is ended once: when the executor tells the stage ended, with the stage's own end, or else at the end of the flow, which logs each
/// record it had to end.
/// </para>
/// </remarks>
internal sealed class FlowStageRecords : IFlowStageObserver
{
    private readonly IFlowReporter _reporter;
    private readonly Guid? _parent;
    private readonly Func<Result, IFlowStopKind> _stop;
    private readonly ILogger<Graphs.Building.FlowBuildContext> _logger;
    private readonly ConcurrentDictionary<int, Guid> _records = new();

    // The stages whose records were ended, or left open for the host as a host stop says (FDW-3880): nothing more is written for them.
    private readonly ConcurrentDictionary<int, bool> _ended = new();

    /// <summary>Initializes a new instance of the <see cref="FlowStageRecords"/> class.</summary>
    /// <param name="reporter">Writes the records.</param>
    /// <param name="parent">The record the stage records are children of; none for the run itself.</param>
    /// <param name="stop">
    /// Says why the flow was stopped when a record is ended: a stage with a component that did not succeed is closed Cancelled for a cancel, not Failed
    /// (FDW-3784), and is left open for a host stop (FDW-3880). It is given the outcome the record ends with, since a run that ends cancelled closes its stage
    /// Cancelled whoever cancelled it (FDW-6067).
    /// </param>
    /// <param name="logger">The logger.</param>
    public FlowStageRecords(IFlowReporter reporter, Guid? parent, Func<Result, IFlowStopKind> stop, ILogger<Graphs.Building.FlowBuildContext> logger)
    {
        _reporter = reporter;
        _parent = parent;
        _stop = stop;
        _logger = logger;
    }

    /// <summary>Names a stage by its number.</summary>
    /// <param name="stage">The stage number; 0 for no stage.</param>
    /// <returns>"Stage 1", "Stage 2" ...; "No stage" for 0.</returns>
    public static string NameOf(int stage) => stage == 0 ? "No stage" : $"Stage {stage}";

    /// <inheritdoc />
    /// <remarks>The stage's id is made here (FDW-9639): the record is written in the background, and the stage's components name it before it is.</remarks>
    public Task StageStarting(int stage, CancellationToken cancellationToken = default)
    {
        var record = Guid.CreateVersion7();
        _records[stage] = record;
        return _reporter.StepStarting(record, NameOf(stage), _parent, cancellationToken);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The events of the stage's components, its links and its totals are written and its record is ended, with the stage's own end (FDW-9639). A stage that
    /// never started has no record, and nothing is written for it.
    /// </remarks>
    public Task StageEnded(FlowStageEnd end, CancellationToken cancellationToken = default)
        => RecordOf(end.Stage) is { } record && _ended.TryAdd(end.Stage, true)
            ? End(end.Stage, record, end.Report, end.Outcome, _stop(end.Outcome), end.EndedAt, cancellationToken)
            : Task.CompletedTask;

    /// <summary>Gets the record of a stage that has started.</summary>
    /// <param name="stage">The stage number.</param>
    /// <returns>The record's identifier; none when the stage has not started.</returns>
    public Guid? RecordOf(int stage) => _records.TryGetValue(stage, out var record) ? record : null;

    /// <summary>Records what a load destination has committed, under the record of the stage it runs in (FDW-3785).</summary>
    /// <param name="stage">The destination's stage number.</param>
    /// <param name="commit">What it has committed so far.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>A task that completes when it is recorded; at once when the stage has no record.</returns>
    public Task Committed(int stage, DestinationCommit commit, CancellationToken cancellationToken)
    {
        return RecordOf(stage) is { } record ? _reporter.DestinationCommitted(record, commit, cancellationToken) : Task.CompletedTask;
    }

    /// <summary>
    /// Ends the record of each started stage that is still open at the end of the level's flow: its stage's end was not told when the stage ended. Each one
    /// is logged, and ended with the flow's end; a record already ended is not written again.
    /// </summary>
    /// <param name="report">What the level's flow did, for all its stages.</param>
    /// <param name="outcome">How the level's flow ended.</param>
    /// <param name="endedAt">When the level's flow ended.</param>
    /// <param name="cancellationToken">Cancels the writes.</param>
    /// <returns>A task that completes when every open record is ended.</returns>
    public async Task Finish(FlowRunReport report, Result outcome, DateTimeOffset endedAt, CancellationToken cancellationToken)
    {
        var stop = _stop(outcome);
        foreach (var (stage, record) in _records.OrderBy(pair => pair.Key))
        {
            if (_ended.TryAdd(stage, true))
            {
                FlowLog<Graphs.Building.FlowBuildContext>.StageClosedAtFlowEnd(_logger, NameOf(stage), record, stop.Name);
                await End(stage, record, report, outcome, stop, endedAt, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    // Writes the events of one stage's components, the links that leave them and arrive at them, and the stage's totals, and ends its record as the stop says.
    private async Task End(int stage, Guid record, FlowRunReport report, Result outcome, IFlowStopKind stop, DateTimeOffset endedAt, CancellationToken cancellationToken)
    {
        var components = report.Components.Where(component => component.Stage == stage).ToList();
        var names = components.Select(component => component.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var part = new FlowRunReport(
            [.. report.Links.Where(link => names.Contains(link.Link.FromComponent))],
            report.Elapsed,
            components,
            report.FailedComponent is { } failed && names.Contains(failed) ? failed : null,
            report.Rejections is { } rejections ? [.. rejections.Where(rejection => names.Contains(rejection.Component))] : null,
            [.. report.Links.Where(link => !string.IsNullOrEmpty(link.Link.ToComponent) && names.Contains(link.Link.ToComponent) && !names.Contains(link.Link.FromComponent))]);
        await _reporter.FlowFinished(record, part, cancellationToken).ConfigureAwait(false);

        // Why failed or cancelled only where a component of the stage did not succeed: such a component failed the flow, or was stopped with it; a stage
        // that finished before the failure or the cancel is complete.
        await stop.EndRecord(_reporter, record, outcome, components.Any(component => !component.Succeeded), endedAt, cancellationToken).ConfigureAwait(false);
    }
}
