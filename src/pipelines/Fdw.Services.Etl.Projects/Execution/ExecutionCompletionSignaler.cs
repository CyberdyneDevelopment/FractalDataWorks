using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Projects.Abstractions;
using Fdw.Services.Etl.Projects.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Projects.Execution;

/// <summary>
/// Singleton TCS registry allowing the project orchestrator to await pipeline completion
/// without polling. Pipeline executions register a completion source; the
/// PipelineExecutionBackgroundService signals them when done.
/// </summary>
public sealed class ExecutionCompletionSignaler : IExecutionCompletionSignaler
{
    private readonly ConcurrentDictionary<Guid, TaskCompletionSource<Result>> _pending =
        new ConcurrentDictionary<Guid, TaskCompletionSource<Result>>();

    private readonly ILogger<ExecutionCompletionSignaler> _logger;

    /// <summary>Initializes a new instance of <see cref="ExecutionCompletionSignaler"/>.</summary>
    public ExecutionCompletionSignaler(ILogger<ExecutionCompletionSignaler>? logger = null)
    {
        _logger = logger ?? NullLogger<ExecutionCompletionSignaler>.Instance;
    }

    /// <inheritdoc/>
    public void Register(Guid executionItemId)
    {
        var tcs = new TaskCompletionSource<Result>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[executionItemId] = tcs;
    }

    /// <inheritdoc/>
    public void Signal(Guid executionItemId, Result outcome)
    {
        ProjectOrchestratorLog<ExecutionCompletionSignaler>.CompletionSignalReceived(_logger, executionItemId);

        if (_pending.TryGetValue(executionItemId, out var tcs))
        {
            tcs.TrySetResult(outcome);
        }
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Await(Guid executionItemId, CancellationToken cancellationToken = default)
    {
        if (!_pending.TryGetValue(executionItemId, out var tcs))
        {
            return Failure.From(ProjectOrchestratorLog<ExecutionCompletionSignaler>.CompletionSignalNotRegistered(_logger, executionItemId));
        }

        try
        {
            return await tcs.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The waiter's own cancel is not a failure of the run it waits on (FDW-6065): the wait ends cancelled.
            tcs.TrySetCanceled(cancellationToken);
            return Cancelled.From(ProjectOrchestratorLog<ExecutionCompletionSignaler>.CompletionWaitCancelled(_logger, executionItemId));
        }
    }

    /// <inheritdoc/>
    public void Deregister(Guid executionItemId)
    {
        _pending.TryRemove(executionItemId, out _);
    }
}
