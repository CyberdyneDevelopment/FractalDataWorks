using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Etl.Execution.Answering;
using Fdw.Services.Settings;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// Closes every record still open under a stopped or lost run, and then the run's own record (FDW-3787).
/// </summary>
/// <remarks>
/// Why children first: a parent that ends before its children reads as finished while parts of it are still marked running. Why a record
/// that is already terminal is left as it is: a stage that finished, failed or was cancelled before the stop says what happened to it, and
/// closing it again would erase that. Why one routine for the run and everything under it: a cancel (a person's), a graceful stop and the
/// start-up recovery each need exactly this, with their own state, and three copies would drift.
/// </remarks>
internal sealed class OpenRunRecords
{
    private readonly IExecutionTracker _tracker;
    private readonly IExecutionItemTransactions _items;
    private readonly PipelineRunControl _runs;
    private readonly IEffectiveSettingsProvider _settings;
    private readonly string? _store;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="OpenRunRecords"/> class.</summary>
    /// <param name="tracker">The execution tracker.</param>
    /// <param name="items">Writes the execution items.</param>
    /// <param name="runs">The runs this host holds.</param>
    /// <param name="settings">The settings.</param>
    /// <param name="store">The operational store.</param>
    /// <param name="logger">The logger.</param>
    public OpenRunRecords(IExecutionTracker tracker, IExecutionItemTransactions items, PipelineRunControl runs, IEffectiveSettingsProvider settings, string? store, ILogger? logger = null)
    {
        _tracker = tracker;
        _items = items;
        _runs = runs;
        _settings = settings;
        _store = store;
        _logger = logger ?? NullLogger.Instance;
    }

    /// <summary>Makes the records from a host's services.</summary>
    /// <param name="services">The services.</param>
    /// <param name="store">The operational store.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The records.</returns>
    internal static OpenRunRecords Of(IServiceProvider services, string? store, ILogger logger) => new(
        services.GetRequiredService<IExecutionTracker>(), services.GetRequiredService<IExecutionItemTransactions>(), services.GetRequiredService<PipelineRunControl>(),
        services.GetRequiredService<IEffectiveSettingsProvider>(), store, logger);

    /// <summary>Closes the open records under a run, then the run, each in the state <see cref="EndOf"/> gives.</summary>
    /// <param name="runId">The run's execution id.</param>
    /// <param name="finalState">The terminal state of the run.</param>
    /// <param name="resultCode">The result code of each closed record.</param>
    /// <param name="message">The reason the run ended.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or the first record that could not be closed (the others are still tried).</returns>
    public async Task<IGenericResult> Close(
        Guid runId, IExecutionStateType finalState, string resultCode, string message, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(resultCode))
            return GenericResult.Failure(PipelineRunRecoveryLog.CloseResultCodeRequired(_logger, runId));

        if (string.IsNullOrWhiteSpace(message))
            return GenericResult.Failure(PipelineRunRecoveryLog.CloseMessageRequired(_logger, runId));

        var closing = new Closing(runId, finalState, resultCode, message, new PipelineChildStopWait(_settings, _logger));
        var failure = await CloseUnder(runId, closing, cancellationToken).ConfigureAwait(false);
        var run = await _tracker.GetItem(runId, cancellationToken).ConfigureAwait(false);
        if (run.IsFailure || run.Value is null)
        {
            return run;
        }

        var self = await CloseIfOpen(run.Value, closing, cancellationToken).ConfigureAwait(false);
        PipelineRunRecoveryLog.OpenRecordsClosed(_logger, runId, closing.Closed, finalState.Name);
        return failure.IsFailure ? failure : self;
    }

    /// <summary>Holds the open records under a run, children first, then the run when it is open.</summary>
    /// <param name="runId">The run's execution id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The held records, or the first failed read.</returns>
    public async Task<IGenericResult<IReadOnlyList<HeldExecutionItem>>> Hold(Guid runId, CancellationToken cancellationToken = default)
    {
        var run = await _tracker.GetItem(runId, cancellationToken).ConfigureAwait(false);
        if (run.IsFailure || run.Value is null)
        {
            return run.ToNewResult<IReadOnlyList<HeldExecutionItem>>();
        }

        var held = new List<HeldExecutionItem>();
        var all = await HoldOpen(run.Value, held, cancellationToken).ConfigureAwait(false);
        return all.IsFailure
            ? all.ToNewResult<IReadOnlyList<HeldExecutionItem>>()
            : GenericResult<IReadOnlyList<HeldExecutionItem>>.Success(held);
    }

    private async Task<IGenericResult> HoldOpen(IExecutionItem item, List<HeldExecutionItem> held, CancellationToken cancellationToken)
    {
        var children = await _tracker.GetChildren(item.Id, cancellationToken).ConfigureAwait(false);
        if (children.IsFailure || children.Value is null)
        {
            return children;
        }

        foreach (var child in children.Value.Where(EndsWithParent))
        {
            var below = await HoldOpen(child, held, cancellationToken).ConfigureAwait(false);
            if (below.IsFailure)
            {
                return below;
            }
        }

        if (item.State.IsTerminal)
        {
            return GenericResult.Success();
        }

        var own = await _tracker.Hold(item.Id, cancellationToken).ConfigureAwait(false);
        if (own.IsFailure || own.Value is not { } open)
        {
            return own;
        }

        if (!open.Item.State.IsTerminal)
        {
            held.Add(open);
        }

        return GenericResult.Success();
    }

    /// <summary>Gets the state a record under a stopped run ends in.</summary>
    /// <param name="current">The record's state.</param>
    /// <param name="finalState">The terminal state of the run.</param>
    /// <returns>The record's state when it has ended, the run's when the record can end in it, otherwise Cancelled.</returns>
    public static IExecutionStateType EndOf(IExecutionStateType current, IExecutionStateType finalState)
    {
        if (current.IsTerminal)
        {
            return current;
        }

        return current.CanTransitionTo(finalState.Name) ? finalState : ExecutionStateTypes.Cancelled;
    }

    /// <summary>Checks whether a record ends with the run it is under. A run an answer started does not.</summary>
    /// <param name="item">The record.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    internal static bool EndsWithParent(IExecutionItem item) => !AnswerRequests.IsContinuation(item);

    private async Task<IGenericResult> CloseUnder(Guid parentId, Closing closing, CancellationToken cancellationToken)
    {
        var children = await _tracker.GetChildren(parentId, cancellationToken).ConfigureAwait(false);
        if (children.IsFailure || children.Value is null)
        {
            return children;
        }

        // Every running child is told before the first wait, so they stop at the same time.
        List<IExecutionItem> ending = [.. children.Value.Where(EndsWithParent)];
        var runs = ending.Where(IsOpenRun).ToDictionary(run => run.Id, run => ReasonOf(run, closing));
        foreach (var (id, reason) in runs)
        {
            _ = _runs.TryStopWithParent(id, reason, closing.IsHostStop, out _);
        }

        IGenericResult outcome = GenericResult.Success();
        foreach (var child in ending)
        {
            var closed = runs.TryGetValue(child.Id, out var reason)
                ? await EndRunUnder(child, reason, closing, cancellationToken).ConfigureAwait(false)
                : await CloseWithRecordsUnder(child, closing, cancellationToken).ConfigureAwait(false);
            outcome = outcome.IsFailure ? outcome : closed;
        }

        return outcome;
    }

    private async Task<IGenericResult> CloseWithRecordsUnder(IExecutionItem item, Closing closing, CancellationToken cancellationToken)
    {
        var below = await CloseUnder(item.Id, closing, cancellationToken).ConfigureAwait(false);
        var self = await CloseIfOpen(item, closing, cancellationToken).ConfigureAwait(false);
        return below.IsFailure ? below : self;
    }

    private async Task<IGenericResult> CloseIfOpen(IExecutionItem item, Closing closing, CancellationToken cancellationToken)
    {
        if (item.State.IsTerminal)
        {
            return GenericResult.Success();
        }

        return Count(
            item.Id,
            await _tracker.Close(item.Id, EndOf(item.State, closing.FinalState), closing.ResultCode, closing.Message, cancellationToken).ConfigureAwait(false),
            closing);
    }

    private IGenericResult Count(Guid id, IGenericResult closed, Closing closing)
    {
        if (closed.IsFailure)
        {
            PipelineRunRecoveryLog.RecordNotClosed(_logger, id, closed.CurrentMessage);
            return closed;
        }

        closing.Closed++;
        return closed;
    }

    private static bool IsOpenRun(IExecutionItem item) =>
        !item.State.IsTerminal && string.Equals(item.ItemType.Name, ExecutionItemTypes.Job.Name, StringComparison.Ordinal);

    private string ReasonOf(IExecutionItem run, Closing closing) =>
        PipelineRunRecoveryLog.RunEndsWithStoppedRun(_logger, run.Id, run.Name, closing.RunId, closing.FinalState.Name, closing.Message).Message;

    // A run this host holds ends itself, with the runs it started (FDW-10512). Only a run no longer held is ended here.
    private async Task<IGenericResult> EndRunUnder(IExecutionItem run, string reason, Closing closing, CancellationToken cancellationToken)
    {
        while (true)
        {
            var held = await _tracker.Hold(run.Id, cancellationToken).ConfigureAwait(false);
            if (held.IsFailure || held.Value is not { } open)
            {
                PipelineRunRecoveryLog.RecordNotClosed(_logger, run.Id, held.CurrentMessage);
                return held;
            }

            if (open.Item.State.IsTerminal)
            {
                return await CloseUnder(run.Id, closing, cancellationToken).ConfigureAwait(false);
            }

            // Asked after the state is read: a run is held before it starts.
            if (_runs.TryStopWithParent(run.Id, reason, closing.IsHostStop, out var over))
            {
                if (await closing.Wait.Ends(over, cancellationToken).ConfigureAwait(false))
                {
                    continue;
                }

                PipelineRunRecoveryLog.StoppedRunStillRuns(_logger, run.Id, run.Name, closing.RunId, closing.FinalState.Name);
                return await TellUnder(run.Id, closing, cancellationToken).ConfigureAwait(false);
            }

            var below = PipelineRunStartGate.IsWaiting(open.Item) ? GenericResult.Success() : await CloseUnder(run.Id, closing, cancellationToken).ConfigureAwait(false);
            var ended = await EndRun(open, reason, closing, cancellationToken).ConfigureAwait(false);
            if (ended.IsFailure && _runs.Holds(run.Id))
            {
                continue;
            }

            var self = Count(run.Id, ended, closing);
            return below.IsFailure ? below : self;
        }
    }

    // A run that goes on after its stop cannot stop the runs it started.
    private async Task<IGenericResult> TellUnder(Guid parentId, Closing closing, CancellationToken cancellationToken)
    {
        var children = await _tracker.GetChildren(parentId, cancellationToken).ConfigureAwait(false);
        if (children.IsFailure || children.Value is null)
        {
            return children;
        }

        IGenericResult outcome = GenericResult.Success();
        foreach (var child in children.Value.Where(EndsWithParent))
        {
            if (IsOpenRun(child))
            {
                _ = _runs.TryStopWithParent(child.Id, ReasonOf(child, closing), closing.IsHostStop, out _);
            }

            var below = await TellUnder(child.Id, closing, cancellationToken).ConfigureAwait(false);
            outcome = outcome.IsFailure ? outcome : below;
        }

        return outcome;
    }

    // The item, the history row and the stored request of a run end in one transaction (FDW-10509).
    private async Task<IGenericResult> EndRun(HeldExecutionItem open, string reason, Closing closing, CancellationToken cancellationToken)
    {
        if (_store is not { Length: > 0 } store)
            return GenericResult.Failure(PipelineRunRecoveryLog.StoreNotNamed(_logger));

        var endedAt = DateTimeOffset.UtcNow;
        var state = EndOf(open.Item.State, closing.FinalState);
        var ended = new ExecutionUpdateRecord
        {
            Status = state.Name,
            CompletedAt = endedAt,
            DurationMs = open.Item.StartedAt is { } startedAt ? (long)(endedAt - startedAt).TotalMilliseconds : null,
            ErrorMessage = reason,
        };
        return await _items.Write(
            [ExecutionItemWrite.Changing(open) with { End = new ExecutionItemEnd(state, endedAt, closing.ResultCode, reason) }],
            (unit, token) => PipelineRunRows.End(unit, store, open.Item.Id, ended, token),
            cancellationToken).ConfigureAwait(false);
    }

    private sealed record Closing(Guid RunId, IExecutionStateType FinalState, string ResultCode, string Message, PipelineChildStopWait Wait)
    {
        public int Closed { get; set; }

        public bool IsHostStop => string.Equals(FinalState.Name, ExecutionStateTypes.Interrupted.Name, StringComparison.Ordinal);
    }
}
