using System;
using System.Collections.Generic;

namespace Fdw.Services.Etl.Execution;

/// <summary>The stored runs this process is starting or running (FDW-10331).</summary>
internal sealed class PipelineRunsInHand
{
    private readonly System.Threading.Lock _lock = new();
    private readonly Dictionary<Guid, Hand> _runs = [];

    /// <summary>Takes a run before it is stored.</summary>
    /// <param name="executionId">The run.</param>
    public void Take(Guid executionId)
    {
        lock (_lock)
        {
            _runs[executionId] = new Hand(true, false);
        }
    }

    /// <summary>Marks a run as started.</summary>
    /// <param name="executionId">The run.</param>
    /// <returns><see langword="false"/> when it was started already.</returns>
    public bool Begin(Guid executionId)
    {
        lock (_lock)
        {
            if (!_runs.TryGetValue(executionId, out var hand))
            {
                _runs[executionId] = new Hand(false, true);
                return true;
            }

            if (hand.Begun)
            {
                return false;
            }

            _runs[executionId] = hand with { Begun = true };
            return true;
        }
    }

    /// <summary>Undoes <see cref="Begin"/>.</summary>
    /// <param name="executionId">The run.</param>
    public void GiveBack(Guid executionId)
    {
        lock (_lock)
        {
            if (_runs.TryGetValue(executionId, out var hand) && hand.Accepting)
            {
                _runs[executionId] = hand with { Begun = false };
            }
            else
            {
                _ = _runs.Remove(executionId);
            }
        }
    }

    /// <summary>Undoes <see cref="Take"/>.</summary>
    /// <param name="executionId">The run.</param>
    public void LetGo(Guid executionId)
    {
        lock (_lock)
        {
            if (!_runs.TryGetValue(executionId, out var hand))
            {
                return;
            }

            if (hand.Begun)
            {
                _runs[executionId] = hand with { Accepting = false };
            }
            else
            {
                _ = _runs.Remove(executionId);
            }
        }
    }

    /// <summary>Removes a run.</summary>
    /// <param name="executionId">The run.</param>
    public void Release(Guid executionId)
    {
        lock (_lock)
        {
            _ = _runs.Remove(executionId);
        }
    }

    /// <summary>Checks whether a run is in hand.</summary>
    /// <param name="executionId">The run.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public bool Holds(Guid executionId)
    {
        lock (_lock)
        {
            return _runs.ContainsKey(executionId);
        }
    }

    private readonly record struct Hand(bool Accepting, bool Begun);
}
