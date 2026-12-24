using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Execution;

/// <summary>Lets one starter of a stored run through, by moving the run from Scheduled to Triggered (FDW-10331).</summary>
internal static class PipelineRunStartGate
{
    private const string Actor = "EtlServer";

    /// <summary>Asks whether to run the run.</summary>
    /// <param name="role">The slot role.</param>
    /// <param name="tracker">The execution tracker.</param>
    /// <param name="request">The run's request.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The answer.</returns>
    /// <remarks>Takes no cancellation token: a cancelled move may still have been made.</remarks>
    public static async Task<PipelineRunGateAnswer> Ask(ISlotRole role, IExecutionTracker tracker, PipelineExecutionRequest request, ILogger logger)
    {
        if (!request.IsStored)
        {
            return PipelineRunGateAnswer.Run;
        }

        if (request.StartsOnLiveCopy && role.BackgroundWorkMayRun() is not { IsSuccess: true, Value: true })
        {
            PipelineRunRecoveryLog.RunLeftForLiveCopy(logger, request.ExecutionId, request.PipelineName);
            return PipelineRunGateAnswer.Leave;
        }

        var moved = await tracker.TransitionState(request.ExecutionId, ExecutionStateTypes.Triggered, "Pipeline execution triggered", Actor, CancellationToken.None).ConfigureAwait(false);
        if (moved.IsSuccess)
        {
            return PipelineRunGateAnswer.Run;
        }

        var item = await tracker.GetItem(request.ExecutionId, CancellationToken.None).ConfigureAwait(false);
        if (item.IsFailure || item.Value is not { } run || IsWaiting(run))
        {
            PipelineRunRecoveryLog.RunNotMovedYet(logger, request.ExecutionId, request.PipelineName, moved.CurrentMessage);
            return PipelineRunGateAnswer.Leave;
        }

        PipelineRunRecoveryLog.RunStartedElsewhere(logger, request.ExecutionId, request.PipelineName, run.State.Name);
        return run.State.IsTerminal ? PipelineRunGateAnswer.Leave : PipelineRunGateAnswer.RunsElsewhere;
    }

    /// <summary>Checks whether a run has not started.</summary>
    /// <param name="run">The run.</param>
    /// <returns><see langword="true"/> when it has not.</returns>
    internal static bool IsWaiting(IExecutionItem run) =>
        string.Equals(run.State.Name, ExecutionStateTypes.Scheduled.Name, StringComparison.Ordinal)
        || string.Equals(run.State.Name, ExecutionStateTypes.AwaitingApproval.Name, StringComparison.Ordinal);
}
