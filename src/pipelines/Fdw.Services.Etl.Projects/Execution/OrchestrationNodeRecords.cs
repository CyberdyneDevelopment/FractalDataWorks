using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Services.Etl.Projects.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Projects.Execution;

/// <summary>
/// The inner writer of an orchestration run's node records (FDW-9639): writes each record of <see cref="IOrchestrationNodeRecords"/> to the execution items in
/// the run's DI scope. A record that cannot be written is logged with its own line and the next one is written.
/// </summary>
public sealed class OrchestrationNodeRecords : IOrchestrationNodeRecords
{
    private const string Actor = "OrchestrationNodeOrchestrator";

    private readonly IExecutionTracker _tracker;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="OrchestrationNodeRecords"/> class.</summary>
    /// <param name="tracker">The run's execution records.</param>
    /// <param name="logger">The logger.</param>
    public OrchestrationNodeRecords(IExecutionTracker tracker, ILogger<OrchestrationNodeRecords>? logger = null)
    {
        _tracker = tracker;
        _logger = (ILogger?)logger ?? NullLogger.Instance;
    }

    /// <inheritdoc />
    public async Task RootRunning(Guid executionId, CancellationToken cancellationToken = default)
    {
        var moved = await _tracker.TransitionState(executionId, ExecutionStateTypes.Running, "Orchestration started", Actor, cancellationToken).ConfigureAwait(false);
        if (!moved.IsSuccess)
        {
            OrchestrationNodeOrchestratorLog.RootTransitionStateFailed(_logger, executionId, moved.CurrentMessage);
        }
    }

    /// <inheritdoc />
    public async Task ChildRunning(Guid childItemId, CancellationToken cancellationToken = default)
    {
        var moved = await _tracker.TransitionState(childItemId, ExecutionStateTypes.Running, "Child node execution started", Actor, cancellationToken).ConfigureAwait(false);
        if (!moved.IsSuccess)
        {
            OrchestrationNodeOrchestratorLog.ChildTransitionStateFailed(_logger, childItemId, moved.CurrentMessage);
        }
    }

    /// <inheritdoc />
    public async Task ChildEnded(Guid childItemId, bool succeeded, CancellationToken cancellationToken = default)
    {
        var closed = await _tracker.Complete(childItemId, succeeded, succeeded ? "Succeeded" : "Failed", cancellationToken: cancellationToken).ConfigureAwait(false);
        if (!closed.IsSuccess)
        {
            OrchestrationNodeOrchestratorLog.ChildCompleteFailed(_logger, childItemId, closed.CurrentMessage);
        }
    }

    /// <inheritdoc />
    public async Task RootEnded(Guid executionId, bool succeeded, CancellationToken cancellationToken = default)
    {
        var closed = await _tracker.Complete(executionId, succeeded, succeeded ? "Succeeded" : "Failed", cancellationToken: cancellationToken).ConfigureAwait(false);
        if (!closed.IsSuccess)
        {
            OrchestrationNodeOrchestratorLog.RootCompleteFailed(_logger, executionId, closed.CurrentMessage);
        }
    }
}
