using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// What the host holds of one pipeline run from the moment it is queued until it ends: the token that stops it and the gate that pauses
/// it (FDW-2950). Disposing it removes the run from the control.
/// </summary>
public sealed class PipelineRunHandle : IDisposable
{
    private readonly CancellationTokenSource _cancellation;
    private readonly CancellationTokenSource _stopAsked = new();
    private readonly CancellationTokenSource _over = new();
    private readonly ConcurrentDictionary<Guid, PipelineRunHandle> _runs;
    private readonly CancellationToken _stopping;
    private int _cancelRequested;
    private int _timedOut;
    private string? _evaluationReason;
    private string? _parentReason;
    private int _disposed;

    internal PipelineRunHandle(Guid executionId, ConcurrentDictionary<Guid, PipelineRunHandle> runs, CancellationToken stoppingToken)
    {
        ExecutionId = executionId;
        _cancellation = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        _runs = runs;
        _stopping = stoppingToken;
        StopAsked = _stopAsked.Token;
        Over = _over.Token;
        Gate = new PipelineRunPauseGate(() => stoppingToken.IsCancellationRequested && !IsCancelled);
    }

    /// <summary>Gets the execution row's id.</summary>
    public Guid ExecutionId { get; }

    /// <summary>Gets the token that ends with the host's shutdown or with a cancel of this run.</summary>
    public CancellationToken Token => _cancellation.Token;

    /// <summary>Gets the gate the run's flow steps wait at while it is paused.</summary>
    public PipelineRunPauseGate Gate { get; }

    /// <summary>Gets whether a person cancelled this run, as distinct from the host shutting down.</summary>
    public bool IsCancelled => Volatile.Read(ref _cancelRequested) == 1;

    /// <summary>Gets whether the run was stopped because its time limit passed (FDW-3805); it then also reads as cancelled.</summary>
    public bool IsTimedOut => Volatile.Read(ref _timedOut) == 1;

    /// <summary>Stops the run because its time limit passed (FDW-3805): it ends the way a cancel ends it, and says it timed out.</summary>
    /// <summary>Gets a value indicating whether an evaluation stopped the run (FDW-3865).</summary>
    public bool IsEvaluationStopped => Volatile.Read(ref _evaluationReason) is not null;

    /// <summary>Gets why an evaluation stopped the run, or <see langword="null"/> when none did.</summary>
    public string? EvaluationReason => Volatile.Read(ref _evaluationReason);

    /// <summary>Gets the reason of a stop with the parent run, or <see langword="null"/> when there was none.</summary>
    internal string? ParentReason => Volatile.Read(ref _parentReason);

    /// <summary>Gets a value indicating whether the host is stopping the run.</summary>
    internal bool StopsWithHost => _stopping.IsCancellationRequested;

    /// <summary>Gets the token that is cancelled when the run is told to stop, other than by its host.</summary>
    internal CancellationToken StopAsked { get; }

    /// <summary>Gets the token that is cancelled when the run is over.</summary>
    internal CancellationToken Over { get; }

    /// <summary>
    /// Stops the run because an evaluation fired and records why (FDW-3865). Only the first stop counts: a run a person already cancelled, that timed out, or that a
    /// evaluation already stopped keeps its reason.
    /// </summary>
    /// <param name="reason">Why the evaluation stopped the run.</param>
    /// <returns><see langword="true"/> when this stop is the one that ended the run.</returns>
    internal bool StopForEvaluation(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (IsCancelled || Volatile.Read(ref _disposed) == 1)
        {
            return false;
        }

        if (Interlocked.CompareExchange(ref _evaluationReason, reason, null) is not null)
        {
            return false;
        }

        Cancel();
        return true;
    }

    /// <summary>Stops the run with its parent run. Only the first stop counts.</summary>
    /// <param name="reason">The reason.</param>
    /// <returns><see langword="true"/> when this stop is the first.</returns>
    internal bool StopWithParent(string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (IsCancelled || Volatile.Read(ref _disposed) == 1 || Interlocked.CompareExchange(ref _parentReason, reason, null) is not null)
        {
            return false;
        }

        Cancel();
        return true;
    }

    internal void TimeOut()
    {
        Volatile.Write(ref _timedOut, 1);
        Cancel();
    }

    internal void Cancel()
    {
        // Why nothing after disposal: a time limit that fires as the run ends finds the token source disposed, and the run it would stop is over.
        if (Volatile.Read(ref _disposed) == 1)
        {
            return;
        }

        Volatile.Write(ref _cancelRequested, 1);

        // Before the token: its callbacks run inside Cancel.
        _stopAsked.Cancel();
        _cancellation.Cancel();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        _runs.TryRemove(new KeyValuePair<Guid, PipelineRunHandle>(ExecutionId, this));
        _cancellation.Dispose();
        _stopAsked.Dispose();
        _over.Cancel();
        _over.Dispose();
    }
}
