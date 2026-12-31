using System;
using System.Collections.Generic;
using System.Data.Common;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Services.Buffering.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Buffering;

/// <summary>
/// The base of every generated buffered writer (FDW-9639): it queues each call of a <see cref="BufferedAttribute"/> interface and writes the calls to the
/// inner writer in the background, one at a time, in the order they were made.
/// </summary>
/// <typeparam name="TService">The buffered interface.</typeparam>
/// <remarks>
/// <para>
/// The queue holds as many calls as the registration's <see cref="BufferedWriterOptions.Capacity"/>; what a call into a full queue does is the
/// registration's <see cref="BufferedWriterOptions.FullQueueRule"/>. A call made after the drain began is refused and logged.
/// </para>
/// <para>
/// A write that fails in its store, times out, or finds the scope of its inner writer disposed is logged with the call's own line and the writer goes on
/// with the next call. Anything else is a fault of the writer: it ends the writer, and the drain throws it.
/// </para>
/// <para>
/// An inner writer that is an <see cref="IHoldingBufferedWriter"/> is given, in one pass, the call and every call queued behind it when the call is taken,
/// and writes them together; a call queued alone is given alone.
/// </para>
/// </remarks>
public abstract class BufferedWriter<TService> : IBufferedWriter, IDisposable
    where TService : class
{
    private readonly IBufferedTarget<TService> _target;
    private readonly BufferedWriterOptions _options;
    private readonly ILogger<BufferedWriter<TService>> _logger;
    private readonly Queue<PendingCall> _queue = new();
    private readonly List<KeyValuePair<long, TaskCompletionSource<bool>>> _flushes = [];
    private readonly object _gate = new();
    private readonly SemaphoreSlim _room;
    private readonly SemaphoreSlim _calls = new(0);
    private readonly List<TaskCompletionSource<bool>> _drains = [];
    private readonly Task _loop;

    // Two owners let go of the semaphores: Dispose, and the loop, which outlives a drain that gave up.
    private int _owners = 2;

    // 1 once Dispose has let go.
    private int _disposed;

    // Callers waiting for room; when the loop ends they are let in, find the writer closed, and are refused.
    private int _waiting;

    // 1 once the loop has ended.
    private int _ended;

    // Guarded by _gate.
    private bool _closed;
    private long _accepted;
    private long _written;

    /// <summary>Initializes a new instance of the <see cref="BufferedWriter{TService}"/> class and starts its loop.</summary>
    /// <param name="writer">The name of the buffered interface, for the log lines.</param>
    /// <param name="target">Where the calls are written.</param>
    /// <param name="options">The rule for a full queue, the queue's capacity and the drain limit.</param>
    /// <param name="logger">The logger.</param>
    protected BufferedWriter(string writer, IBufferedTarget<TService> target, BufferedWriterOptions options, ILogger<BufferedWriter<TService>>? logger)
    {
        Writer = writer;
        _target = target;
        _options = options;
        _logger = logger ?? NullLogger<BufferedWriter<TService>>.Instance;
        _room = new SemaphoreSlim(options.Capacity);
        _loop = Task.Run(WriteAll, CancellationToken.None);
    }

    /// <inheritdoc />
    public string Writer { get; }

    /// <inheritdoc />
    public int Unwritten
    {
        get
        {
            lock (_gate)
            {
                return (int)(_accepted - _written);
            }
        }
    }

    /// <summary>Gets where the calls are written; an inline call takes its lease from it.</summary>
    protected IBufferedTarget<TService> Target => _target;

    private bool HasEnded => Volatile.Read(ref _ended) == 1;

    /// <inheritdoc />
    public async Task Flushed(CancellationToken cancellationToken = default)
    {
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            if (_written >= _accepted || HasEnded)
            {
                return;
            }

            _flushes.Add(new KeyValuePair<long, TaskCompletionSource<bool>>(_accepted, done));
        }

        using var stop = cancellationToken.Register(() => done.TrySetCanceled(cancellationToken));
        await done.Task.ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<int> Drain(CancellationToken cancellationToken = default)
    {
        var ended = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            _ = HasEnded ? ended.TrySetResult(true) : AddDrain(ended);
        }

        Close();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var first = await Task.WhenAny(ended.Task, Task.Delay(_options.DrainLimit, limit.Token)).ConfigureAwait(false);
        limit.Cancel();
        if (first != ended.Task)
        {
            var unwritten = Unwritten;
            BufferedWriterLog<BufferedWriter<TService>>.DrainGaveUp(_logger, unwritten, Writer, _options.DrainLimit.TotalSeconds);
            return unwritten;
        }

        // Why a fault is thrown here: a writer ended by a fault of its own is not taken for one whose calls were written.
        if (_loop.Exception?.InnerException is { } fault)
        {
            ExceptionDispatchInfo.Capture(fault).Throw();
        }

        BufferedWriterLog<BufferedWriter<TService>>.Drained(_logger, Writer);
        return 0;
    }

    /// <summary>Lets go of the writer's semaphores; they are disposed once its loop has ended too. Call it after <see cref="Drain"/>.</summary>
    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    /// <summary>Queues a call of an awaiting caller; a full queue applies the registration's rule.</summary>
    /// <param name="call">The member called, for the log lines.</param>
    /// <param name="write">Writes the call to the inner writer.</param>
    /// <param name="cancellationToken">Ends the caller's wait for room; it is not the write's.</param>
    /// <returns>A task that completes when the call is queued or refused.</returns>
    protected async Task Enqueue(string call, Func<TService, Task> write, CancellationToken cancellationToken = default)
    {
        if (HasEnded)
        {
            _ = AfterEnd(call);
            return;
        }

        // Why None for the room the queue has: a caller whose run was cancelled still has its call kept; its token only ends a wait for room.
        if (await _room.WaitAsync(0, CancellationToken.None).ConfigureAwait(false) || await Room(call, cancellationToken).ConfigureAwait(false))
        {
            Accept(call, write);
        }
    }

    /// <summary>Queues a call of a caller that cannot await (a member that returns <see langword="void"/>); a full queue applies the registration's rule.</summary>
    /// <param name="call">The member called, for the log lines.</param>
    /// <param name="write">Writes the call to the inner writer.</param>
    protected void EnqueueNow(string call, Func<TService, Task> write)
    {
        if (HasEnded)
        {
            _ = AfterEnd(call);
            return;
        }

        if (_room.Wait(0, CancellationToken.None) || RoomNow(call))
        {
            Accept(call, write);
        }
    }

    /// <summary>Lets go of the writer's semaphores when disposing.</summary>
    /// <param name="disposing">Whether the writer is being disposed, and not finalized.</param>
    protected virtual void Dispose(bool disposing)
    {
        if (!disposing || Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        Close();
        LetGo();
    }

    // Guarded by _gate: the drain is let go when the loop ends.
    private bool AddDrain(TaskCompletionSource<bool> ended)
    {
        _drains.Add(ended);
        return true;
    }

    // The queue is full: the rule decides. A caller that waits is counted, so the end of the loop can let it in to be refused.
    private async Task<bool> Room(string call, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _waiting);
        try
        {
            return HasEnded ? AfterEnd(call) : await _options.FullQueueRule.WhenFull(_room, cancellationToken).ConfigureAwait(false) || Refused(call);
        }
        finally
        {
            Interlocked.Decrement(ref _waiting);
        }
    }

    private bool RoomNow(string call)
    {
        Interlocked.Increment(ref _waiting);
        try
        {
            return HasEnded ? AfterEnd(call) : _options.FullQueueRule.WhenFullNow(_room) || Refused(call);
        }
        finally
        {
            Interlocked.Decrement(ref _waiting);
        }
    }

    private bool Refused(string call)
    {
        BufferedWriterLog<BufferedWriter<TService>>.CallRefused(_logger, Writer, call, _options.Capacity);
        return false;
    }

    private bool AfterEnd(string call)
    {
        BufferedWriterLog<BufferedWriter<TService>>.CallAfterEnd(_logger, Writer, call);
        return false;
    }

    // The call has room: it is queued, unless the drain has begun, when it is refused and its room given back.
    private void Accept(string call, Func<TService, Task> write)
    {
        bool closed;
        lock (_gate)
        {
            closed = _closed;
            if (!closed)
            {
                _queue.Enqueue(new PendingCall(call, write));
                _accepted++;
            }
        }

        if (closed)
        {
            _room.Release();
            _ = AfterEnd(call);
            return;
        }

        BufferedWriterLog<BufferedWriter<TService>>.CallQueued(_logger, Writer, call);
        _calls.Release();
    }

    // Ends the queue: what it holds is still written, and a call made after is refused. The loop is woken once more to find it closed.
    private void Close()
    {
        lock (_gate)
        {
            if (_closed)
            {
                return;
            }

            _closed = true;
        }

        _calls.Release();
    }

    [RunsToCompletion("Calls already accepted are still to be written; a stop would lose their records.")]
    private async Task WriteAll()
    {
        try
        {
            while (await Next().ConfigureAwait(false) is { } pending)
            {
                Written(await Write(pending).ConfigureAwait(false));
            }
        }
        finally
        {
            Ended();
        }
    }

    // The next call in the order it was made, or none once the queue is closed and empty. Its room is given back as it leaves the queue.
    [RunsToCompletion("Calls already accepted are still to be written; a stop would lose their records.")]
    private async Task<PendingCall?> Next()
    {
        while (true)
        {
            await _calls.WaitAsync(CancellationToken.None).ConfigureAwait(false);
            lock (_gate)
            {
                if (_queue.Count > 0)
                {
                    var pending = _queue.Dequeue();
                    _room.Release();
                    return pending;
                }

                if (_closed)
                {
                    return null;
                }
            }
        }
    }

    // Writes the call, and with it, in one pass of a holding inner writer, every call queued behind it. Answers how many calls were written.
    [RunsToCompletion("Calls already accepted are still to be written; a stop would lose their records.")]
    private async Task<int> Write(PendingCall pending)
    {
        List<PendingCall> behind = [];
        await Attempt(pending.Call, async () =>
        {
            var lease = _target.Lease();
            await using (lease.ConfigureAwait(false))
            {
                if (lease.Writer is not IHoldingBufferedWriter holder || (behind = Queued()).Count == 0)
                {
                    await pending.Write(lease.Writer).ConfigureAwait(false);
                    return;
                }

                holder.HoldWrites();
                await Attempt(pending.Call, () => pending.Write(lease.Writer)).ConfigureAwait(false);
                foreach (var next in behind)
                    await Attempt(next.Call, () => next.Write(lease.Writer)).ConfigureAwait(false);

                await holder.WriteHeld().ConfigureAwait(false);
            }
        }).ConfigureAwait(false);
        return behind.Count + 1;
    }

    // Every call queued now, taken from the queue with its room given back. Why the calls semaphore is not taken down with them: a wake-up that finds the
    // queue empty waits again.
    private List<PendingCall> Queued()
    {
        List<PendingCall> queued = [];
        lock (_gate)
        {
            while (_queue.Count > 0)
            {
                queued.Add(_queue.Dequeue());
                _room.Release();
            }
        }

        return queued;
    }

    // Why only these: the store failed or timed out, or the scope that holds the inner writer ended before the call was written. Each is the call's own line, and
    // the writer goes on. Anything else is a fault of the writer and ends it.
    [RunsToCompletion("The call is a record already accepted; a stop would lose it.")]
    private async Task Attempt(string call, Func<Task> write)
    {
        try
        {
            await write().ConfigureAwait(false);
        }
        catch (DbException ex)
        {
            BufferedWriterLog<BufferedWriter<TService>>.WriteFailedInStore(_logger, ex, Writer, call);
        }
        catch (TimeoutException ex)
        {
            BufferedWriterLog<BufferedWriter<TService>>.WriteTimedOut(_logger, ex, Writer, call);
        }
        catch (ObjectDisposedException ex)
        {
            BufferedWriterLog<BufferedWriter<TService>>.WriteScopeEnded(_logger, ex, Writer, call);
        }
    }

    // More calls written: the flushes that waited for them are let go.
    private void Written(int count)
    {
        List<TaskCompletionSource<bool>> done = [];
        lock (_gate)
        {
            _written += count;
            for (var index = _flushes.Count - 1; index >= 0; index--)
            {
                if (_flushes[index].Key <= _written)
                {
                    done.Add(_flushes[index].Value);
                    _flushes.RemoveAt(index);
                }
            }
        }

        done.ForEach(flush => flush.TrySetResult(true));
    }

    // The loop has ended, written out or by a fault: no call is taken after it, the callers waiting for room are let in to be refused, and every flush is let go.
    private void Ended()
    {
        List<TaskCompletionSource<bool>> waiters;
        lock (_gate)
        {
            _closed = true;
            Volatile.Write(ref _ended, 1);
            waiters = [.. _flushes.ConvertAll(flush => flush.Value), .. _drains];
            _flushes.Clear();
            _drains.Clear();
        }

        if (Volatile.Read(ref _waiting) is var waiting and > 0)
        {
            _room.Release(waiting);
        }

        waiters.ForEach(waiter => waiter.TrySetResult(true));
        LetGo();
    }

    // The last owner to let go disposes the semaphores.
    private void LetGo()
    {
        if (Interlocked.Decrement(ref _owners) == 0)
        {
            _room.Dispose();
            _calls.Dispose();
        }
    }

    // A queued call: the member, for the log lines, and the write of it.
    private sealed record PendingCall(string Call, Func<TService, Task> Write);
}
