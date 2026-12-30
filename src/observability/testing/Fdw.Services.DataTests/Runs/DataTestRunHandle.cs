using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;

namespace Fdw.Services.DataTests.Runs;

/// <summary>What the process holds of one running data test run.</summary>
public sealed class DataTestRunHandle : IDisposable
{
    private readonly ConcurrentDictionary<Guid, DataTestRunHandle> _runs;
    private readonly CancellationTokenSource _cancellation;
    private readonly Lock _gate = new();
    private bool _disposed;

    internal DataTestRunHandle(Guid executionId, ConcurrentDictionary<Guid, DataTestRunHandle> runs, CancellationToken cancellationToken)
    {
        ExecutionId = executionId;
        _runs = runs;
        _cancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        Token = _cancellation.Token;
    }

    /// <summary>Gets the run's execution item.</summary>
    public Guid ExecutionId { get; }

    /// <summary>Gets the token the run's steps are run with.</summary>
    public CancellationToken Token { get; }

    internal bool Cancel()
    {
        lock (_gate)
        {
            if (_disposed)
                return false;

            _cancellation.Cancel();
            return true;
        }
    }

    /// <summary>Lets the run go.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
                return;

            _disposed = true;
            _runs.TryRemove(new KeyValuePair<Guid, DataTestRunHandle>(ExecutionId, this));
            _cancellation.Dispose();
        }
    }
}
