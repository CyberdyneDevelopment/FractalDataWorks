using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Services.Pipelines.Hubs;

namespace Fdw.Services.Pipelines.Notifications;

/// <summary>
/// Service to broadcast pipeline status updates to connected SignalR clients.
/// </summary>
/// <remarks>
/// Every method takes a <c>cancellationToken</c> as its last parameter (FDW-7429): the caller's, which ends a delivery that goes over the network (the relay). The hub
/// implementation accepts it and ends nothing with it, because the typed hub client calls it makes take no token; a caller that sends the final status of a run that was
/// cancelled passes none, so the event still goes out.
/// </remarks>
public interface IPipelineStatusBroadcaster
{
    /// <summary>
    /// Broadcasts a status change for a pipeline execution.
    /// </summary>
    /// <param name="pipelineName">The pipeline name.</param>
    /// <param name="executionId">The execution ID.</param>
    /// <param name="status">The new status.</param>
    /// <param name="message">Optional message.</param>
    /// <param name="orgId">
    /// The owning organization of the pipeline, used to scope the broadcast to that org's firehose
    /// (<c>org:{orgId}:pipeline-updates</c>). <see langword="null"/> (the default) means no org
    /// firehose is targeted — the pipeline/execution groups still receive it, and there is no global
    /// cross-org firehose. The authoritative execution path (the background executor) always passes the
    /// pipeline's owning org; direct callers that do not resolve it leave it null.
    /// </param>
    /// <param name="cancellationToken">Ends the delivery when it is cancelled; see the remarks of the interface.</param>
    Task BroadcastStatusChange(string pipelineName, Guid executionId, string status, string? message = null, Guid? orgId = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Broadcasts progress update for a pipeline execution. The trailing <c>orgId</c> scopes the
    /// broadcast to the owning org's firehose (see <see cref="BroadcastStatusChange"/>).
    /// </summary>
    Task BroadcastProgress(
        string pipelineName,
        Guid executionId,
        int recordsExtracted,
        int recordsTransformed,
        int recordsLoaded,
        int recordsFailed,
        int progressPercentage,
        Guid? orgId = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Broadcasts execution completion for a pipeline.
    /// </summary>
    /// <param name="completion">The completion details.</param>
    /// <param name="orgId">The owning org for firehose scoping; see <see cref="BroadcastStatusChange"/>.</param>
    /// <param name="cancellationToken">Ends the delivery when it is cancelled; see the remarks of the interface.</param>
    Task BroadcastCompletion(PipelineExecutionComplete completion, Guid? orgId = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Broadcasts per-task status and counter update to the <c>execution:{executionId}</c> group.
    /// Coalesced at <c>BroadcastHz</c> frequency; the final (terminal) broadcast is always sent.
    /// </summary>
    Task BroadcastTaskStatus(
        Guid executionId,
        Guid taskId,
        string status,
        long recordsIn,
        long recordsOut,
        long recordsDiscarded,
        long recordsHeld,
        bool sampleBufferAtCapacity,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Broadcasts the current record-flow count for an edge.
    /// Coalesced at <c>BroadcastHz</c> frequency.
    /// </summary>
    Task BroadcastEdgeFlow(
        Guid executionId,
        Guid sourceTaskId,
        Guid targetTaskId,
        long recordsFlowed,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Broadcasts that a test execution has been paused.
    /// </summary>
    Task BroadcastExecutionPaused(Guid executionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Broadcasts that a test execution has been resumed.
    /// </summary>
    Task BroadcastExecutionResumed(Guid executionId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Broadcasts the components of a run in flight (FDW-3778) to the execution, pipeline and, when <paramref name="orgId"/>
    /// is given, the owning org's firehose group, as <see cref="BroadcastStatusChange"/> does.
    /// </summary>
    /// <param name="update">The run's components.</param>
    /// <param name="orgId">The owning org for firehose scoping; see <see cref="BroadcastStatusChange"/>.</param>
    /// <param name="cancellationToken">Ends the delivery when it is cancelled; see the remarks of the interface.</param>
    Task BroadcastComponents(PipelineComponentsUpdate update, Guid? orgId = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sends a piece of a run's stream to the group of the person it is addressed to (FDW-6140), and to no other.
    /// </summary>
    /// <param name="piece">The piece, with its sequence in the stored stream.</param>
    /// <param name="cancellationToken">Ends the delivery when it is cancelled; see the remarks of the interface.</param>
    /// <returns>A task that completes when the piece has been sent.</returns>
    Task BroadcastRunPiece(PipelineRunPieceUpdate piece, CancellationToken cancellationToken = default);
}
