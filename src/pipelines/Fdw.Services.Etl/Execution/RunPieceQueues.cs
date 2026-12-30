using System;
using System.Collections.Concurrent;

namespace Fdw.Services.Etl.Execution;

/// <summary>The queues of the runs this host carries out now, by run, so every scope of the host that writes or reads a run's pieces goes through the one queue.</summary>
public sealed class RunPieceQueues
{
    private readonly ConcurrentDictionary<Guid, RunPieceQueue> _open = new();

    internal RunPieceQueue? Of(Guid executionId) => _open.TryGetValue(executionId, out var queue) ? queue : null;

    /// <summary>Opens a run's queue; a run that has one already keeps it.</summary>
    /// <param name="executionId">The run.</param>
    /// <param name="make">Makes the queue; it is given what removes it when it closes.</param>
    /// <returns>The queue opened, or <see langword="null"/> when the run has one.</returns>
    internal RunPieceQueue? Open(Guid executionId, Func<Action<RunPieceQueue>, RunPieceQueue> make)
    {
        var queue = make(closed => _open.TryRemove(new(executionId, closed)));
        return _open.TryAdd(executionId, queue) ? queue : null;
    }
}
