using System;
using System.Collections.Concurrent;

namespace Fdw.Services.Etl.Execution;

/// <summary>Says when this host last removed the old pieces of a tenant's run streams, so many steps in a minute remove them once.</summary>
public sealed class RunStreamSweeps
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(1);

    private readonly TimeProvider _time;
    private readonly ConcurrentDictionary<Guid, DateTimeOffset> _swept = new();

    /// <summary>Initializes a new instance of the <see cref="RunStreamSweeps"/> class.</summary>
    /// <param name="time">The clock.</param>
    public RunStreamSweeps(TimeProvider time)
    {
        _time = time;
    }

    /// <summary>Takes the tenant's turn to be swept, for one caller in each minute.</summary>
    /// <param name="tenantId">The tenant.</param>
    /// <returns>Whether the caller sweeps.</returns>
    public bool TryTake(Guid tenantId)
    {
        var now = _time.GetUtcNow();
        if (!_swept.TryGetValue(tenantId, out var last))
        {
            return _swept.TryAdd(tenantId, now);
        }

        return now - last >= Interval && _swept.TryUpdate(tenantId, now, last);
    }

    /// <summary>Gives the turn back after a sweep that failed, so the next step sweeps.</summary>
    /// <param name="tenantId">The tenant.</param>
    public void GiveBack(Guid tenantId) => _swept.TryRemove(tenantId, out _);
}
