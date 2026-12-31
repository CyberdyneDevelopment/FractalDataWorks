using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Results;

namespace Fdw.Services.Data.Abstractions;

/// <summary>
/// The containers one pipeline run looked up because they are not recorded (FDW-7988), held for that run only.
/// </summary>
/// <remarks>
/// <para>
/// A run opens its set when its steps start and disposes it when they end, however they end; what was held is gone with it. The set flows with the run's
/// asynchronous work, so every step of the run, parallel ones included, sees it and no other run does. A pipeline that a step starts opens its own set,
/// which stands in for this one until it ends.
/// </para>
/// <para>
/// Nothing in it is written anywhere. A lookup that found nothing, broke or was cancelled is not held, so a later step asks again; steps that ask for one
/// container at once share one gate, so one lookup answers them when it finds the container, and no step is cancelled by another step's token.
/// </para>
/// </remarks>
public sealed class RunContainers : IDisposable
{
    private static readonly AsyncLocal<RunContainers?> Held = new();

    private readonly ConcurrentDictionary<string, Result<IDataContainer>> _found = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _gates = new(StringComparer.OrdinalIgnoreCase);
    private readonly RunContainers? _previous;
    private bool _disposed;

    private RunContainers(Guid executionId, RunContainers? previous)
    {
        ExecutionId = executionId;
        _previous = previous;
    }

    /// <summary>Gets the set of the run whose work is running here, or null outside a run.</summary>
    public static RunContainers? Current => Held.Value;

    /// <summary>Gets the run the set belongs to.</summary>
    public Guid ExecutionId { get; }

    /// <summary>Opens a run's set; dispose it when the run's steps end.</summary>
    /// <param name="executionId">The run.</param>
    /// <returns>The set.</returns>
    public static RunContainers Open(Guid executionId)
    {
        var opened = new RunContainers(executionId, Held.Value);
        Held.Value = opened;
        return opened;
    }

    /// <summary>
    /// Leaves the run's set for a block of work that is not the run's own steps: the start check and the claims of a run that a step starts. Dispose the
    /// answer when the block ends.
    /// </summary>
    /// <returns>What restores the set.</returns>
    public static IDisposable Outside() => new Restore(Held.Value);

    /// <summary>Gets a container the run holds, or looks it up once and holds it when the lookup found it.</summary>
    /// <remarks>
    /// One gate per key: the caller that holds it makes the lookup with its own token, and a caller that asks meanwhile waits for the gate with its own
    /// token, then takes the container the first one found or, when that one found none, makes the lookup itself. A caller is never cancelled by another
    /// caller's token. A lookup that answered a failure, or was cancelled, or threw, leaves nothing held.
    /// </remarks>
    /// <param name="key">The container's key: its store, path and name.</param>
    /// <param name="lookUp">Looks the container up with the token it is given.</param>
    /// <param name="cancellationToken">This caller's token: it ends this caller's wait for the gate and is passed to the lookup this caller makes.</param>
    /// <returns>The container, or the lookup's failure, which is not held.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IDataContainer>> Hold(
        string key, Func<CancellationToken, Task<Result<IDataContainer>>> lookUp, CancellationToken cancellationToken = default)
    {
        if (_found.TryGetValue(key, out var held))
        {
            return held;
        }

        var gate = _gates.GetOrAdd(key, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_found.TryGetValue(key, out held))
            {
                return held;
            }

            var answer = await lookUp(cancellationToken).ConfigureAwait(false);
            if (answer.HasSucceeded(out _))
            {
                _found[key] = answer;
            }

            return answer;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _found.Clear();
        foreach (var gate in _gates.Values)
        {
            gate.Dispose();
        }

        _gates.Clear();
        if (ReferenceEquals(Held.Value, this))
        {
            Held.Value = _previous;
        }

        _disposed = true;
    }

    // Puts back the set in force when a block outside the run began.
    private sealed class Restore : IDisposable
    {
        private readonly RunContainers? _kept;

        internal Restore(RunContainers? kept)
        {
            _kept = kept;
            Held.Value = null;
        }

        public void Dispose() => Held.Value = _kept;
    }
}
