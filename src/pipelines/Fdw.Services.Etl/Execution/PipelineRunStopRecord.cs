using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Tracking;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Execution;

/// <summary>The stop of a run, kept as an event of the run (FDW-10521).</summary>
internal static class PipelineRunStopRecord
{
    /// <summary>The event type.</summary>
    public const string Event = "run.stopRequested";

    private const string OutcomeEntry = "outcome";
    private const string ReasonEntry = "reason";

    /// <summary>Writes the stop of a run.</summary>
    /// <param name="tracker">The execution tracker.</param>
    /// <param name="executionId">The run.</param>
    /// <param name="stop">The stop.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Success, or the failed write.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result> Write(IExecutionTracker tracker, Guid executionId, PipelineRunStop stop, CancellationToken cancellationToken = default)
    {
        var recorded = await tracker.RecordEvent(
            executionId,
            Event,
            $"The run was told to stop: {stop.Reason}",
            new Dictionary<string, object?>(StringComparer.Ordinal) { [OutcomeEntry] = stop.Outcome.Name, [ReasonEntry] = stop.Reason },
            cancellationToken: cancellationToken).ConfigureAwait(false);
        return recorded.WithoutValue();
    }

    /// <summary>Reads the stop of a run.</summary>
    /// <typeparam name="TOwner">The class that logs.</typeparam>
    /// <param name="tracker">The execution tracker.</param>
    /// <param name="executionId">The run.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The stop, no value when the run has none, or the failed read.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<PipelineRunStop?>> Read<TOwner>(IExecutionTracker tracker, Guid executionId, ILogger<TOwner> logger, CancellationToken cancellationToken = default)
    {
        var events = await tracker.GetEvents(executionId, cancellationToken).ConfigureAwait(false);
        if (!events.HasSucceeded(out var eventsValue) || eventsValue is null)
        {
            return events.PassUp<PipelineRunStop?>();
        }

        if (eventsValue.LastOrDefault(candidate => string.Equals(candidate.EventType, Event, StringComparison.Ordinal)) is not { } kept)
        {
            return Result<PipelineRunStop?>.NoValue();
        }

        return EventValues.Text(kept.Data, OutcomeEntry) is { Length: > 0 } name && EventValues.Text(kept.Data, ReasonEntry) is { Length: > 0 } reason
            && PipelineRunOutcomes.ByName(name) is var outcome && !ReferenceEquals(outcome, PipelineRunOutcomes.NotFound)
            ? Result<PipelineRunStop?>.Succeeded(new PipelineRunStop(outcome, reason))
            : Failure.From(PipelineRunRecoveryLog<TOwner>.StopNotReadable(logger, executionId));
    }
}
