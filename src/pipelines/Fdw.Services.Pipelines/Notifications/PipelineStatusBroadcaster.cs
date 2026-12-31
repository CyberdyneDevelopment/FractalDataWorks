using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.ServiceTypes;
using Fdw.SignalR;
using Fdw.Services.Pipelines.Hubs;
using Fdw.Services.Pipelines.Logging;

namespace Fdw.Services.Pipelines.Notifications;

/// <summary>
/// Default implementation of <see cref="IPipelineStatusBroadcaster"/> using SignalR.
/// Task and edge updates are coalesced at the pipeline hub's declared <c>BroadcastHz</c> (FDW-3956) to prevent
/// flooding connected clients during high-throughput executions.
/// </summary>
public sealed class PipelineStatusBroadcaster
    : SignalRBroadcaster<PipelineStatusHub, IPipelineStatusHubClient>, IPipelineStatusBroadcaster
{
    private readonly ILogger<PipelineStatusBroadcaster> _logger;
    private readonly TimeProvider _time;
    private readonly int _broadcastHz;

    private readonly ConcurrentDictionary<string, long> _lastBroadcastTick = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of <see cref="PipelineStatusBroadcaster"/>.
    /// </summary>
    /// <remarks>
    /// The coalescing rate is the pipeline hub's declared <see cref="PipelineHubOption.BroadcastHz"/>, or a host's override of it (FDW-3956);
    /// nothing in this class assumes one. A rate that is missing or not positive stops the broadcaster from being built, naming the key.
    /// </remarks>
    /// <param name="hubContext">The context of the pipeline hub.</param>
    /// <param name="time">The clock of the coalescing window and of each update's timestamp.</param>
    /// <param name="logger">The logger.</param>
    /// <exception cref="InvalidOperationException">The hub declares no positive rate and no host overrides it.</exception>
    public PipelineStatusBroadcaster(
        IHubContext<PipelineStatusHub, IPipelineStatusHubClient> hubContext,
        TimeProvider time,
        ILogger<PipelineStatusBroadcaster>? logger = null)
        : base(hubContext, logger ?? NullLogger<PipelineStatusBroadcaster>.Instance)
    {
        _time = time;
        _logger = logger ?? NullLogger<PipelineStatusBroadcaster>.Instance;
        if (!ServiceTypeDefaults.TryResolve(new PipelineHubOption(), PipelineHubOption.BroadcastHz, out var declared) || declared is not int hz || hz <= 0)
        {
            throw new InvalidOperationException(
                SignalRBroadcasterLog<PipelineStatusBroadcaster>.BroadcastRateNotDeclared(_logger, PipelineHubOption.BroadcastHz, declared?.ToString() ?? string.Empty).Message);
        }

        _broadcastHz = hz;
        SignalRBroadcasterLog<PipelineStatusBroadcaster>.BroadcasterConfigured(_logger, _broadcastHz);
    }

    /// <inheritdoc/>
    // The token ends the wait for a send; the hub client calls (client.OnStatusChanged and the rest) take none.
    public Task BroadcastStatusChange(string pipelineName, Guid executionId, string status, string? message = null, Guid? orgId = null, CancellationToken cancellationToken = default)
    {
        var update = new PipelineStatusUpdate
        {
            PipelineName = pipelineName,
            ExecutionId = executionId,
            Status = status,
            Message = message,
            Timestamp = _time.GetUtcNow().UtcDateTime
        };

        return BroadcastToGroups(
            update,
            (client, evt) => client.OnStatusChanged(evt),
            cancellationToken,
            FirehoseGroups(orgId, pipelineName, executionId));
    }

    /// <inheritdoc/>
    public Task BroadcastProgress(
        string pipelineName,
        Guid executionId,
        int recordsExtracted,
        int recordsTransformed,
        int recordsLoaded,
        int recordsFailed,
        int progressPercentage,
        Guid? orgId = null,
        CancellationToken cancellationToken = default)
    {
        var update = new PipelineProgressUpdate
        {
            PipelineName = pipelineName,
            ExecutionId = executionId,
            RecordsExtracted = recordsExtracted,
            RecordsTransformed = recordsTransformed,
            RecordsLoaded = recordsLoaded,
            RecordsFailed = recordsFailed,
            ProgressPercentage = progressPercentage,
            Timestamp = _time.GetUtcNow().UtcDateTime
        };

        return BroadcastToGroups(
            update,
            (client, evt) => client.OnProgressUpdated(evt),
            cancellationToken,
            FirehoseGroups(orgId, pipelineName, executionId));
    }

    /// <inheritdoc/>
    public Task BroadcastCompletion(PipelineExecutionComplete completion, Guid? orgId = null, CancellationToken cancellationToken = default)
    {
        return BroadcastToGroups(
            completion,
            (client, evt) => client.OnExecutionCompleted(evt),
            cancellationToken,
            FirehoseGroups(orgId, completion.PipelineName, completion.ExecutionId));
    }

    private string[] FirehoseGroups(Guid? orgId, string pipelineName, Guid executionId)
    {
        if (orgId.HasValue)
        {
            SignalRBroadcasterLog<PipelineStatusBroadcaster>.OrgFirehoseTargeted(_logger, orgId.Value, executionId);
            return new[]
            {
                $"org:{orgId.Value}:pipeline-updates",
                $"pipeline:{pipelineName}",
                $"execution:{executionId}"
            };
        }

        SignalRBroadcasterLog<PipelineStatusBroadcaster>.NoOrgFirehose(_logger, executionId);
        return new[] { $"pipeline:{pipelineName}", $"execution:{executionId}" };
    }

    /// <inheritdoc/>
    public Task BroadcastRunPiece(PipelineRunPieceUpdate piece, CancellationToken cancellationToken = default)
        => BroadcastToGroups(
            new PipelineRunPieceUpdate
            {
                ClaimRootId = piece.ClaimRootId,
                PersonId = piece.PersonId,
                Sequence = piece.Sequence,
                ExecutionId = piece.ExecutionId,
                Kind = piece.Kind,
                StepName = piece.StepName,
                Text = piece.Text,
                CreatedAt = piece.CreatedAt,
            },
            (client, evt) => client.OnRunPiece(evt),
            cancellationToken,
            [.. piece.Followers.Prepend(piece.PersonId).Distinct().Select(person => HubScopes.User(person.ToString("D")))]);

    /// <inheritdoc/>
    public Task BroadcastComponents(PipelineComponentsUpdate update, Guid? orgId = null, CancellationToken cancellationToken = default)
        => BroadcastToGroups(
            update,
            (client, evt) => client.OnComponentsChanged(evt),
            cancellationToken,
            FirehoseGroups(orgId, update.PipelineName, update.ExecutionId));

    /// <inheritdoc/>
    public Task BroadcastTaskStatus(
        Guid executionId,
        Guid taskId,
        string status,
        long recordsIn,
        long recordsOut,
        long recordsDiscarded,
        long recordsHeld,
        bool sampleBufferAtCapacity,
        CancellationToken cancellationToken = default)
    {
        var coalesceKey = $"task:{executionId:N}:{taskId:N}";

        var isTerminal = IsTerminalStatus(status);
        if (!isTerminal && ShouldCoalesce(coalesceKey))
        {
            SignalRBroadcasterLog<PipelineStatusBroadcaster>.TaskStatusBroadcastCoalesced(_logger, executionId, taskId);
            return Task.CompletedTask;
        }

        if (isTerminal)
        {
            SignalRBroadcasterLog<PipelineStatusBroadcaster>.TaskStatusTerminalBroadcast(_logger, executionId, taskId);
        }

        RecordBroadcast(coalesceKey);

        var update = new PipelineTaskStatusUpdate
        {
            ExecutionId = executionId,
            TaskId = taskId,
            Status = status,
            RecordsIn = recordsIn,
            RecordsOut = recordsOut,
            RecordsDiscarded = recordsDiscarded,
            RecordsHeld = recordsHeld,
            SampleBufferAtCapacity = sampleBufferAtCapacity,
            Timestamp = _time.GetUtcNow().UtcDateTime
        };

        return BroadcastToGroups(
            update,
            (client, evt) => client.OnTaskStatusChanged(evt),
            cancellationToken,
            $"execution:{executionId}");
    }

    /// <inheritdoc/>
    public Task BroadcastEdgeFlow(
        Guid executionId,
        Guid sourceTaskId,
        Guid targetTaskId,
        long recordsFlowed,
        CancellationToken cancellationToken = default)
    {
        var coalesceKey = $"edge:{executionId:N}:{sourceTaskId:N}:{targetTaskId:N}";
        if (ShouldCoalesce(coalesceKey))
        {
            SignalRBroadcasterLog<PipelineStatusBroadcaster>.EdgeFlowBroadcastCoalesced(_logger, executionId, sourceTaskId, targetTaskId);
            return Task.CompletedTask;
        }

        RecordBroadcast(coalesceKey);

        var update = new PipelineEdgeFlowUpdate
        {
            ExecutionId = executionId,
            SourceTaskId = sourceTaskId,
            TargetTaskId = targetTaskId,
            RecordsFlowed = recordsFlowed,
            Timestamp = _time.GetUtcNow().UtcDateTime
        };

        return BroadcastToGroups(
            update,
            (client, evt) => client.OnEdgeFlow(evt),
            cancellationToken,
            $"execution:{executionId}");
    }

    /// <inheritdoc/>
    public Task BroadcastExecutionPaused(Guid executionId, CancellationToken cancellationToken = default)
    {
        return BroadcastToGroups(
            executionId,
            (client, id) => client.OnExecutionPaused(id),
            cancellationToken,
            $"execution:{executionId}");
    }

    /// <inheritdoc/>
    public Task BroadcastExecutionResumed(Guid executionId, CancellationToken cancellationToken = default)
    {
        return BroadcastToGroups(
            executionId,
            (client, id) => client.OnExecutionResumed(id),
            cancellationToken,
            $"execution:{executionId}");
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Coalescing helpers
    // ─────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Returns true if the broadcast for <paramref name="key"/> should be skipped because the
    /// minimum inter-broadcast interval has not elapsed.
    /// </summary>
    private bool ShouldCoalesce(string key)
    {
        if (_broadcastHz <= 0) return false;
        var intervalTicks = TimeSpan.FromMilliseconds(1000.0 / _broadcastHz).Ticks;
        var now = _time.GetUtcNow().Ticks;
        if (!_lastBroadcastTick.TryGetValue(key, out var last)) return false;
        return (now - last) < intervalTicks;
    }

    private void RecordBroadcast(string key)
    {
        _lastBroadcastTick[key] = _time.GetUtcNow().Ticks;
    }

    private static bool IsTerminalStatus(string status)
        => string.Equals(status, "Complete", StringComparison.OrdinalIgnoreCase)
        || string.Equals(status, "Failed", StringComparison.OrdinalIgnoreCase)
        || string.Equals(status, "Cancelled", StringComparison.OrdinalIgnoreCase)
        || string.Equals(status, "Interrupted", StringComparison.OrdinalIgnoreCase)
        || string.Equals(status, "TimedOut", StringComparison.OrdinalIgnoreCase);
}

