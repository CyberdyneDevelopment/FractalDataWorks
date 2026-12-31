using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.MessageLogging;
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
    private readonly ILogger<OpenRunRecords> _logger;

    /// <summary>Initializes a new instance of the <see cref="OpenRunRecords"/> class.</summary>
    /// <param name="tracker">The execution tracker.</param>
    /// <param name="items">Writes the execution items.</param>
    /// <param name="runs">The runs this host holds.</param>
    /// <param name="settings">The settings.</param>
    /// <param name="store">The operational store.</param>
    /// <param name="logger">The logger.</param>
    public OpenRunRecords(IExecutionTracker tracker, IExecutionItemTransactions items, PipelineRunControl runs, IEffectiveSettingsProvider settings, string? store, ILogger<OpenRunRecords>? logger = null)
    {
        _tracker = tracker;
        _items = items;
        _runs = runs;
        _settings = settings;
        _store = store;
        _logger = logger ?? NullLogger<OpenRunRecords>.Instance;
    }

    /// <summary>Makes the records from a host's services.</summary>
    /// <typeparam name="TOwner">The class that logs.</typeparam>
    /// <param name="services">The services.</param>
    /// <param name="store">The operational store.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The records.</returns>
    internal static OpenRunRecords Of<TOwner>(IServiceProvider services, string? store, ILogger<TOwner> logger) => new(
        services.GetRequiredService<IExecutionTracker>(), services.GetRequiredService<IExecutionItemTransactions>(), services.GetRequiredService<PipelineRunControl>(),
        services.GetRequiredService<IEffectiveSettingsProvider>(), store, logger.ForOwner<OpenRunRecords>());

    /// <summary>Closes the open records under a run, then the run, each in the state <see cref="EndOf"/> gives.</summary>
    /// <param name="runId">The run's execution id.</param>
    /// <param name="finalState">The terminal state of the run.</param>
    /// <param name="resultCode">The result code of each closed record.</param>
    /// <param name="message">The reason the run ended.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or the first record that could not be closed (the others are still tried).</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Close(
        Guid runId, IExecutionStateType finalState, string resultCode, string message, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(resultCode))
            return Failure.From(PipelineRunRecoveryLog<OpenRunRecords>.CloseResultCodeRequired(_logger, runId));

        if (string.IsNullOrWhiteSpace(message))
            return Failure.From(PipelineRunRecoveryLog<OpenRunRecords>.CloseMessageRequired(_logger, runId));

        var closing = new Closing(runId, finalState, resultCode, message, new PipelineChildStopWait(_settings, _logger.ForOwner<PipelineChildStopWait>()));
        var failure = await CloseUnder(runId, closing, cancellationToken).ConfigureAwait(false);
        var run = await _tracker.GetItem(runId, cancellationToken).ConfigureAwait(false);
        if (!run.HasSucceeded(out var runValue) || runValue is null)
        {
            return run.PassUp();
        }

        var self = await CloseIfOpen(runValue, closing, cancellationToken).ConfigureAwait(false);
        PipelineRunRecoveryLog<OpenRunRecords>.OpenRecordsClosed(_logger, runId, closing.Closed, finalState.Name);
        return !failure.IsSuccess ? failure : self;
    }

    /// <summary>Holds the open records under a run, children first, then the run when it is open.</summary>
    /// <param name="runId">The run's execution id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The held records, or the first failed read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<HeldExecutionItem>>> Hold(Guid runId, CancellationToken cancellationToken = default)
    {
        var run = await _tracker.GetItem(runId, cancellationToken).ConfigureAwait(false);
        if (!run.HasSucceeded(out var runValue) || runValue is null)
        {
            return run.PassUp<IReadOnlyList<HeldExecutionItem>>();
        }

        var held = new List<HeldExecutionItem>();
        var all = await HoldOpen(runValue, held, cancellationToken).ConfigureAwait(false);
        return !all.IsSuccess
            ? all.PassUp<IReadOnlyList<HeldExecutionItem>>()
            : Result<IReadOnlyList<HeldExecutionItem>>.Succeeded(held);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> HoldOpen(IExecutionItem item, List<HeldExecutionItem> held, CancellationToken cancellationToken)
    {
        var children = await _tracker.GetChildren(item.Id, cancellationToken).ConfigureAwait(false);
        if (!children.HasSucceeded(out var childrenValue) || childrenValue is null)
        {
            return children.PassUp();
        }

        foreach (var child in childrenValue.Where(EndsWithParent))
        {
            var below = await HoldOpen(child, held, cancellationToken).ConfigureAwait(false);
            if (!below.IsSuccess)
            {
                return below;
            }
        }

        if (item.State.IsTerminal)
        {
            return Result.Succeeded();
        }

        var own = await _tracker.Hold(item.Id, cancellationToken).ConfigureAwait(false);
        if (!own.HasSucceeded(out var open) || open is null)
        {
            return own.PassUp();
        }

        if (!open.Item.State.IsTerminal)
        {
            held.Add(open);
        }

        return Result.Succeeded();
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

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> CloseUnder(Guid parentId, Closing closing, CancellationToken cancellationToken)
    {
        var children = await _tracker.GetChildren(parentId, cancellationToken).ConfigureAwait(false);
        if (!children.HasSucceeded(out var childrenValue) || childrenValue is null)
        {
            return children.PassUp();
        }

        // Every running child is told before the first wait, so they stop at the same time.
        List<IExecutionItem> ending = [.. childrenValue.Where(EndsWithParent)];
        var runs = ending.Where(IsOpenRun).ToDictionary(run => run.Id, run => ReasonOf(run, closing));
        foreach (var (id, reason) in runs)
        {
            _ = _runs.TryStopWithParent(id, reason, closing.IsHostStop, out _);
        }

        var outcome = Result.Succeeded();
        foreach (var child in ending)
        {
            var closed = runs.TryGetValue(child.Id, out var reason)
                ? await EndRunUnder(child, reason, closing, cancellationToken).ConfigureAwait(false)
                : await CloseWithRecordsUnder(child, closing, cancellationToken).ConfigureAwait(false);
            outcome = !outcome.IsSuccess ? outcome : closed;
        }

        return outcome;
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> CloseWithRecordsUnder(IExecutionItem item, Closing closing, CancellationToken cancellationToken)
    {
        var below = await CloseUnder(item.Id, closing, cancellationToken).ConfigureAwait(false);
        var self = await CloseIfOpen(item, closing, cancellationToken).ConfigureAwait(false);
        return !below.IsSuccess ? below : self;
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> CloseIfOpen(IExecutionItem item, Closing closing, CancellationToken cancellationToken)
    {
        if (item.State.IsTerminal)
        {
            return Result.Succeeded();
        }

        return Count(
            item.Id,
            await _tracker.Close(item.Id, EndOf(item.State, closing.FinalState), closing.ResultCode, closing.Message, cancellationToken).ConfigureAwait(false),
            closing);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result Count(Guid id, Result closed, Closing closing)
    {
        if (closed.IsFailure)
        {
            PipelineRunRecoveryLog<OpenRunRecords>.RecordNotClosed(_logger, id, closed.CurrentMessage);
        }

        if (closed.IsSuccess)
        {
            closing.Closed++;
        }

        return closed;
    }

    private static bool IsOpenRun(IExecutionItem item) =>
        !item.State.IsTerminal && string.Equals(item.ItemType.Name, ExecutionItemTypes.Job.Name, StringComparison.Ordinal);

    private string ReasonOf(IExecutionItem run, Closing closing) =>
        PipelineRunRecoveryLog<OpenRunRecords>.RunEndsWithStoppedRun(_logger, run.Id, run.Name, closing.RunId, closing.FinalState.Name, closing.Message).Message;

    // A run this host holds ends itself, with the runs it started (FDW-10512). Only a run no longer held is ended here.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> EndRunUnder(IExecutionItem run, string reason, Closing closing, CancellationToken cancellationToken)
    {
        while (true)
        {
            var held = await _tracker.Hold(run.Id, cancellationToken).ConfigureAwait(false);
            if (held.IsCancelled)
            {
                return held.PassUp();
            }

            if (!held.HasSucceeded(out var open) || open is null)
            {
                PipelineRunRecoveryLog<OpenRunRecords>.RecordNotClosed(_logger, run.Id, held.CurrentMessage);
                return held.PassUp();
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

                PipelineRunRecoveryLog<OpenRunRecords>.StoppedRunStillRuns(_logger, run.Id, run.Name, closing.RunId, closing.FinalState.Name);
                return await TellUnder(run.Id, closing, cancellationToken).ConfigureAwait(false);
            }

            var below = PipelineRunStartGate.IsWaiting(open.Item) ? Result.Succeeded() : await CloseUnder(run.Id, closing, cancellationToken).ConfigureAwait(false);
            var ended = await EndRun(open, reason, closing, cancellationToken).ConfigureAwait(false);
            if (ended.IsFailure && _runs.Holds(run.Id))
            {
                // This copy started the run after its state was read: the next round stops it. The write has logged its refusal.
                ended.LogAndEnd(refused => refused);
                continue;
            }

            var self = Count(run.Id, ended, closing);
            return !below.IsSuccess ? below : self;
        }
    }

    // A run that goes on after its stop cannot stop the runs it started.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> TellUnder(Guid parentId, Closing closing, CancellationToken cancellationToken)
    {
        var children = await _tracker.GetChildren(parentId, cancellationToken).ConfigureAwait(false);
        if (!children.HasSucceeded(out var childrenValue) || childrenValue is null)
        {
            return children.PassUp();
        }

        var refused = new List<Result>();
        foreach (var child in childrenValue.Where(EndsWithParent))
        {
            if (IsOpenRun(child))
            {
                _ = _runs.TryStopWithParent(child.Id, ReasonOf(child, closing), closing.IsHostStop, out _);
            }

            var below = await TellUnder(child.Id, closing, cancellationToken).ConfigureAwait(false);
            if (below.IsCancelled)
            {
                return below;
            }

            if (below.IsFailure)
            {
                refused.Add(below);
            }
        }

        return refused.Count == 0 ? Result.Succeeded() : Failure.Combine(refused);
    }

    // The item, the history row and the stored request of a run end in one transaction (FDW-10509).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result> EndRun(HeldExecutionItem open, string reason, Closing closing, CancellationToken cancellationToken)
    {
        if (_store is not { Length: > 0 } store)
            return Failure.From(PipelineRunRecoveryLog<OpenRunRecords>.StoreNotNamed(_logger));

        var endedAt = DateTimeOffset.UtcNow;
        var state = EndOf(open.Item.State, closing.FinalState);
        var ended = new ExecutionUpdateRecord
        {
            Status = state.Name,
            CompletedAt = endedAt,
            DurationMs = open.Item.StartedAt is { } startedAt ? (long)(endedAt - startedAt).TotalMilliseconds : null,
            ErrorMessage = reason,
        };
        var written = await _items.Write(
            [ExecutionItemWrite.Changing(open) with { End = new ExecutionItemEnd(state, endedAt, closing.ResultCode, reason) }],
            (unit, token) => PipelineRunRows.End(unit, store, open.Item.Id, ended, token),
            cancellationToken).ConfigureAwait(false);
        return written.WithoutValue();
    }

    private sealed record Closing(Guid RunId, IExecutionStateType FinalState, string ResultCode, string Message, PipelineChildStopWait Wait)
    {
        public int Closed { get; set; }

        public bool IsHostStop => string.Equals(FinalState.Name, ExecutionStateTypes.Interrupted.Name, StringComparison.Ordinal);
    }
}
