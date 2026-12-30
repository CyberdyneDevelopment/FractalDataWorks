using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Results;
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
    private readonly ILogger<OrchestrationNodeRecords> _logger;

    /// <summary>Initializes a new instance of the <see cref="OrchestrationNodeRecords"/> class.</summary>
    /// <param name="tracker">The run's execution records.</param>
    /// <param name="logger">The logger.</param>
    public OrchestrationNodeRecords(IExecutionTracker tracker, ILogger<OrchestrationNodeRecords>? logger = null)
    {
        _tracker = tracker;
        _logger = logger ?? NullLogger<OrchestrationNodeRecords>.Instance;
    }

    /// <inheritdoc />
    public async Task RootRunning(Guid executionId, CancellationToken cancellationToken = default)
    {
        var moved = await _tracker.TransitionState(executionId, ExecutionStateTypes.Running, "Orchestration started", Actor, cancellationToken).ConfigureAwait(false);
        if (!moved.IsSuccess)
        {
            // A record has no caller: the run goes on without it.
            moved.LogAndEnd(reason => OrchestrationNodeOrchestratorLog<OrchestrationNodeRecords>.RootTransitionStateFailed(_logger, executionId, reason.Message));
        }
    }

    /// <inheritdoc />
    public async Task ChildRunning(Guid childItemId, CancellationToken cancellationToken = default)
    {
        var moved = await _tracker.TransitionState(childItemId, ExecutionStateTypes.Running, "Child node execution started", Actor, cancellationToken).ConfigureAwait(false);
        if (!moved.IsSuccess)
        {
            // A record has no caller: the run goes on without it.
            moved.LogAndEnd(reason => OrchestrationNodeOrchestratorLog<OrchestrationNodeRecords>.ChildTransitionStateFailed(_logger, childItemId, reason.Message));
        }
    }

    /// <inheritdoc />
    public async Task ChildEnded(Guid childItemId, Result outcome, CancellationToken cancellationToken = default)
    {
        var closed = await Close(childItemId, outcome, cancellationToken).ConfigureAwait(false);
        if (!closed.IsSuccess)
        {
            // A record has no caller: the run goes on without it.
            closed.LogAndEnd(reason => OrchestrationNodeOrchestratorLog<OrchestrationNodeRecords>.ChildCompleteFailed(_logger, childItemId, reason.Message));
        }
    }

    /// <inheritdoc />
    public async Task RootEnded(Guid executionId, Result outcome, CancellationToken cancellationToken = default)
    {
        var closed = await Close(executionId, outcome, cancellationToken).ConfigureAwait(false);
        if (!closed.IsSuccess)
        {
            // A record has no caller: the run goes on without it.
            closed.LogAndEnd(reason => OrchestrationNodeOrchestratorLog<OrchestrationNodeRecords>.RootCompleteFailed(_logger, executionId, reason.Message));
        }
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result> Close(Guid itemId, Result outcome, CancellationToken cancellationToken)
    {
        var end = OrchestrationNodeOrchestrator.EndStateOf(outcome);
        return _tracker.Close(itemId, end, OrchestrationNodeOrchestrator.StatusOf(end), outcome.IsSuccess ? null : FailureRecordText.Of(outcome), cancellationToken);
    }
}
