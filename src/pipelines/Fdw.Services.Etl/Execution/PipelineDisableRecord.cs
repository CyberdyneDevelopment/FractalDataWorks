using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Results;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Etl.Tracking;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>Keeps the record of a failure-rule disable as an event of the run that passed the evaluation (FDW-3864).</summary>
public sealed class PipelineDisableRecord : IPipelineDisableRecord
{
    /// <summary>The event type the record is kept under.</summary>
    public const string Event = "pipeline.disabled";

    private readonly IExecutionTracker _tracker;
    private readonly ILogger<PipelineDisableRecord> _logger;

    /// <summary>Initializes a new instance of the <see cref="PipelineDisableRecord"/> class.</summary>
    public PipelineDisableRecord(IExecutionTracker tracker, ILogger<PipelineDisableRecord>? logger = null)
    {
        _tracker = tracker;
        _logger = logger ?? NullLogger<PipelineDisableRecord>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Write(Guid runId, string pipelineName, int consecutiveFailures, string reason, IReadOnlyList<PipelineRunOutcome> failures, CancellationToken cancellationToken = default)
    {
        var data = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["consecutiveFailures"] = consecutiveFailures,
            ["reason"] = reason,
            ["failures"] = JsonSerializer.Serialize(failures),
        };
        var recorded = await _tracker.RecordEvent(
            runId, Event, string.Create(CultureInfo.InvariantCulture, $"Pipeline '{pipelineName}' was disabled by its failure rule after {consecutiveFailures} failures in a row"), data,
            cancellationToken: cancellationToken).ConfigureAwait(false);
        if (recorded.IsCancelled)
        {
            return recorded.WithoutValue();
        }

        return recorded.IsFailure ? recorded.Caused(PipelineFailureRuleLog<PipelineDisableRecord>.DisableRecordNotWritten(_logger, runId, pipelineName, recorded.FailureReason().Message)).PassUp() : Result.Succeeded();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<PipelineDisableEvidence>> Read(Guid runId, CancellationToken cancellationToken = default)
    {
        var events = await _tracker.GetEvents(runId, cancellationToken).ConfigureAwait(false);
        if (!events.HasSucceeded(out var eventsValue) || eventsValue is null)
        {
            return events.PassUp<PipelineDisableEvidence>();
        }

        var recorded = eventsValue.LastOrDefault(candidate => string.Equals(candidate.EventType, Event, StringComparison.Ordinal));
        if (EventValues.Number(recorded?.Data, "consecutiveFailures") is not { } count
            || EventValues.Text(recorded?.Data, "reason") is not { } why
            || EventValues.Text(recorded?.Data, "failures") is not { } json)
        {
            return Failure.From(PipelineFailureRuleLog<PipelineDisableRecord>.DisableRecordMissing(_logger, runId));
        }

        var list = JsonSerializer.Deserialize<List<PipelineRunOutcome>>(json);
        return list is null
            ? Failure.From(PipelineFailureRuleLog<PipelineDisableRecord>.DisableRecordMissing(_logger, runId))
            : Result<PipelineDisableEvidence>.Succeeded(new PipelineDisableEvidence(Convert.ToInt32(count), why, list));
    }
}
