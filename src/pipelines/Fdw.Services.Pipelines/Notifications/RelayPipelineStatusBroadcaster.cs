using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Services.Pipelines.Hubs;
using Fdw.Services.Pipelines.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Pipelines.Notifications;

/// <summary>
/// The <see cref="IPipelineStatusBroadcaster"/> of a host that serves no hub: each broadcast becomes a
/// <see cref="PipelineEventRequest"/> handed to the host that does, through the pipeline event client (FDW-3773).
/// </summary>
/// <remarks>
/// A delivery that fails is logged with a MessageLogging code and the returned task still completes: the
/// interface returns a plain task, and a run must not fail because a browser could not be told.
/// </remarks>
public sealed class RelayPipelineStatusBroadcaster : IPipelineStatusBroadcaster
{
    private readonly IPipelineEventClient _client;
    private readonly ILogger<RelayPipelineStatusBroadcaster> _logger;

    /// <summary>Initializes a new instance of the <see cref="RelayPipelineStatusBroadcaster"/> class.</summary>
    public RelayPipelineStatusBroadcaster(IPipelineEventClient client, ILogger<RelayPipelineStatusBroadcaster>? logger = null)
    {
        _client = client;
        _logger = logger ?? NullLogger<RelayPipelineStatusBroadcaster>.Instance;
    }

    /// <inheritdoc />
    public Task BroadcastStatusChange(string pipelineName, Guid executionId, string status, string? message = null, Guid? orgId = null, CancellationToken cancellationToken = default)
        => Send(new PipelineEventRequest
        {
            Kind = PipelineEventKinds.StatusChanged.Name,
            OrgId = orgId,
            Status = new PipelineStatusUpdate { PipelineName = pipelineName, ExecutionId = executionId, Status = status, Message = message },
        }, cancellationToken);

    /// <inheritdoc />
    public Task BroadcastProgress(string pipelineName, Guid executionId, int recordsExtracted, int recordsTransformed, int recordsLoaded, int recordsFailed, int progressPercentage, Guid? orgId = null, CancellationToken cancellationToken = default)
        => Send(new PipelineEventRequest
        {
            Kind = PipelineEventKinds.Progress.Name,
            OrgId = orgId,
            Progress = new PipelineProgressUpdate
            {
                PipelineName = pipelineName, ExecutionId = executionId, RecordsExtracted = recordsExtracted,
                RecordsTransformed = recordsTransformed, RecordsLoaded = recordsLoaded, RecordsFailed = recordsFailed,
                ProgressPercentage = progressPercentage,
            },
        }, cancellationToken);

    /// <inheritdoc />
    public Task BroadcastCompletion(PipelineExecutionComplete completion, Guid? orgId = null, CancellationToken cancellationToken = default)
        => Send(new PipelineEventRequest { Kind = PipelineEventKinds.Completed.Name, OrgId = orgId, Completion = completion  }, cancellationToken);

    /// <inheritdoc />
    public Task BroadcastTaskStatus(Guid executionId, Guid taskId, string status, long recordsIn, long recordsOut, long recordsDiscarded, long recordsHeld, bool sampleBufferAtCapacity, CancellationToken cancellationToken = default)
        => Send(new PipelineEventRequest
        {
            Kind = PipelineEventKinds.TaskStatus.Name,
            Task = new PipelineTaskStatusUpdate
            {
                ExecutionId = executionId, TaskId = taskId, Status = status, RecordsIn = recordsIn, RecordsOut = recordsOut,
                RecordsDiscarded = recordsDiscarded, RecordsHeld = recordsHeld, SampleBufferAtCapacity = sampleBufferAtCapacity,
            },
        }, cancellationToken);

    /// <inheritdoc />
    public Task BroadcastEdgeFlow(Guid executionId, Guid sourceTaskId, Guid targetTaskId, long recordsFlowed, CancellationToken cancellationToken = default)
        => Send(new PipelineEventRequest
        {
            Kind = PipelineEventKinds.EdgeFlow.Name,
            EdgeFlow = new PipelineEdgeFlowUpdate { ExecutionId = executionId, SourceTaskId = sourceTaskId, TargetTaskId = targetTaskId, RecordsFlowed = recordsFlowed },
        }, cancellationToken);

    /// <inheritdoc />
    public Task BroadcastComponents(PipelineComponentsUpdate update, Guid? orgId = null, CancellationToken cancellationToken = default)
        => Send(new PipelineEventRequest { Kind = PipelineEventKinds.ComponentsChanged.Name, OrgId = orgId, Components = update  }, cancellationToken);

    /// <inheritdoc />
    public Task BroadcastRunPiece(PipelineRunPieceUpdate piece, CancellationToken cancellationToken = default)
        => Send(new PipelineEventRequest { Kind = PipelineEventKinds.RunPiece.Name, RunPiece = piece  }, cancellationToken);

    /// <inheritdoc />
    public Task BroadcastExecutionPaused(Guid executionId, CancellationToken cancellationToken = default)
        => Send(new PipelineEventRequest { Kind = PipelineEventKinds.Paused.Name, ExecutionId = executionId  }, cancellationToken);

    /// <inheritdoc />
    public Task BroadcastExecutionResumed(Guid executionId, CancellationToken cancellationToken = default)
        => Send(new PipelineEventRequest { Kind = PipelineEventKinds.Resumed.Name, ExecutionId = executionId  }, cancellationToken);

    private async Task Send(PipelineEventRequest request, CancellationToken cancellationToken)
    {
        try
        {
            var result = await _client.Relay(request, cancellationToken).ConfigureAwait(false);
            if (result.IsFailure)
            {
                // An event that is not delivered never fails the run it is about.
                result.LogAndEnd(reason => PipelineEventRelayLog<RelayPipelineStatusBroadcaster>.RelayFailed(_logger, request.Kind, reason.Message));
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Why nothing is logged (FDW-7429): the caller cancelled, so the delivery ended on purpose; it is not a failed relay and it never fails the run.
        }
        catch (Exception exception)
        {
            PipelineEventRelayLog<RelayPipelineStatusBroadcaster>.RelayException(_logger, exception, request.Kind);
        }
    }
}
