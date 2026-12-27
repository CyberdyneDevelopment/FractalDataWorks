using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// The pieces of one run on a host that answers for a piece that cannot be written (<see cref="IRunPieceFailures"/>): they are written one after another in the order they were made,
/// while the steps go on.
/// </summary>
/// <remarks>
/// Each piece is written in the execution context of the code that made it, so it is judged as that code is. Once the run is stopped, every later piece is refused with the reason, which
/// is what keeps the next step from starting.
/// </remarks>
internal sealed class RunPieceQueue : IAsyncDisposable
{
    private readonly IRunStream _stream;
    private readonly IRunPieceFailures _failures;
    private readonly RunPieceQueueSettings _settings;
    private readonly Action<RunPieceQueue> _closed;
    private readonly ILogger _logger;

    // Neither is disposed: a write that was given up may still end after the queue is closed and uses both. Neither holds anything that needs it, as no wait handle and no timer is asked of them.
    [SuppressMessage("Reliability", "CA2213:Disposable fields should be disposed", Justification = "A write that was given up releases it after the queue is closed; without a wait handle it holds nothing.")]
    private readonly SemaphoreSlim _room;

    [SuppressMessage("Reliability", "CA2213:Disposable fields should be disposed", Justification = "A write that was given up reads its token after the queue is closed; without a timer it holds nothing.")]
    private readonly CancellationTokenSource _abandon = new();

    private readonly Lock _gate = new();

    // Guarded by _gate. The turn of the last piece taken: it is open once that piece is written or answered, and whoever waits for it opens it again.
    [SuppressMessage("Reliability", "CA2213:Disposable fields should be disposed", Justification = "A write that was given up opens it after the queue is closed; without a wait handle it holds nothing.")]
    private SemaphoreSlim _last = new(1);
    private IGenericResult? _stopped;
    private bool _isClosed;

    /// <summary>Initializes a new instance of the <see cref="RunPieceQueue"/> class.</summary>
    /// <param name="stream">Writes a piece.</param>
    /// <param name="failures">Answers for a piece that cannot be written.</param>
    /// <param name="settings">What the queue holds and how long it is waited for.</param>
    /// <param name="closed">Told when the queue takes no more pieces.</param>
    /// <param name="logger">The logger.</param>
    public RunPieceQueue(IRunStream stream, IRunPieceFailures failures, RunPieceQueueSettings settings, Action<RunPieceQueue> closed, ILogger logger)
    {
        _stream = stream;
        _failures = failures;
        _settings = settings;
        _closed = closed;
        _logger = logger;
        _room = new SemaphoreSlim(settings.Capacity);
    }

    /// <summary>Takes a piece to write after the ones before it.</summary>
    /// <param name="piece">The piece.</param>
    /// <param name="cancellationToken">Ends the wait for room.</param>
    /// <returns>Success once it is taken, the failure that stopped the run, or <see langword="null"/> when the queue is closed.</returns>
    public async Task<IGenericResult?> Take(RunPieceToWrite piece, CancellationToken cancellationToken)
    {
        await _room.WaitAsync(cancellationToken).ConfigureAwait(false);
        lock (_gate)
        {
            if (_stopped is null && !_isClosed)
            {
                var before = _last;
                if (piece.Identity.StreamRetention is null)
                {
                    piece = piece with { Identity = piece.Identity with { StreamRetention = _settings.StreamRetention } };
                }

                var turn = new SemaphoreSlim(0);
                _last = turn;
                _ = Task.Run(() => WriteAfter(before, turn, piece), CancellationToken.None);
                return GenericResult.Success();
            }
        }

        _room.Release();
        return _stopped;
    }

    /// <summary>Waits until every piece taken so far is written or answered.</summary>
    /// <param name="cancellationToken">Ends the wait, not the writes.</param>
    /// <returns>Success, or the failure that stops the run.</returns>
    public async Task<IGenericResult> Settled(CancellationToken cancellationToken = default)
    {
        SemaphoreSlim last;
        lock (_gate)
        {
            last = _last;
        }

        if (!await last.WaitAsync(_settings.SettleLimit, cancellationToken).ConfigureAwait(false))
        {
            return GenericResult.Failure(RunStreamLog.NotSettled(_logger, _settings.SettleLimit.TotalSeconds));
        }

        last.Release();
        lock (_gate)
        {
            return _stopped is { } stopped ? stopped : GenericResult.Success();
        }
    }

    /// <summary>Waits for the pieces and takes no more. What is not written within the limit is given up, so no piece is written after the run's claim has passed on.</summary>
    /// <returns>A task that ends when the queue is closed.</returns>
    public async ValueTask DisposeAsync()
    {
        var deadline = DateTimeOffset.UtcNow + _settings.SettleLimit;
        while (!TryClose())
        {
            var settled = await Settled(CancellationToken.None).ConfigureAwait(false);
            if (settled.IsFailure || DateTimeOffset.UtcNow >= deadline)
            {
                lock (_gate)
                {
                    _stopped ??= settled.IsFailure ? settled : GenericResult.Failure(RunStreamLog.NotSettled(_logger, _settings.SettleLimit.TotalSeconds));
                    _isClosed = true;
                }

                await _abandon.CancelAsync().ConfigureAwait(false);
                break;
            }
        }

        _closed(this);
    }

    private bool TryClose()
    {
        lock (_gate)
        {
            _isClosed |= _last.CurrentCount > 0;
            return _isClosed;
        }
    }

    private async Task WriteAfter(SemaphoreSlim before, SemaphoreSlim turn, RunPieceToWrite piece)
    {
        try
        {
            await before.WaitAsync(CancellationToken.None).ConfigureAwait(false);
            before.Release();
            for (var attempt = 1; !HasStopped(); attempt++)
            {
                var written = await piece.To(_stream, _abandon.Token).ConfigureAwait(false);
                if (written.IsSuccess || !await WritesAgain(piece, attempt, written).ConfigureAwait(false))
                {
                    return;
                }
            }
        }
        catch (Exception ex)
        {
            // Why caught: nobody awaits this write. What it threw is no failure the host can answer, so it stops the run.
            Stop(GenericResult.Failure(RunStreamLog.WriteThrew(_logger, ex, piece.Kind, piece.Identity.ExecutionId)));
        }
        finally
        {
            _room.Release();
            turn.Release();
        }
    }

    private async Task<bool> WritesAgain(RunPieceToWrite piece, int attempt, IGenericResult written)
    {
        var executionId = piece.Identity.ExecutionId;
        var answered = await _failures.Answer(
            new RunPieceFailure
            {
                ExecutionId = executionId, TenantId = piece.Identity.TenantId, Kind = piece.Kind, StepName = piece.Step, Text = piece.Text, Attempt = attempt, Failure = written,
            },
            _abandon.Token).ConfigureAwait(false);
        if (answered.IsSuccess && answered.Value is { StopsTheRun: false } answer)
        {
            _ = RunStreamLog.FailureAnswered(_logger, piece.Kind, executionId, attempt, answer.Name);
            return answer.WritesAgain;
        }

        _ = answered.IsSuccess
            ? RunStreamLog.FailureStopsRun(_logger, piece.Kind, executionId)
            : RunStreamLog.FailureNotAnswered(_logger, piece.Kind, executionId, answered.CurrentMessage);
        Stop(written);
        return false;
    }

    private void Stop(IGenericResult reason)
    {
        lock (_gate)
        {
            _stopped ??= reason;
        }
    }

    private bool HasStopped()
    {
        lock (_gate)
        {
            return _stopped is not null;
        }
    }
}
