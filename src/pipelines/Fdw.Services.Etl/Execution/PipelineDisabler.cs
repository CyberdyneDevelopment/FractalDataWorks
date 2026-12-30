using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;
using Fdw.Services.Etl.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Services.Etl.Evaluations.PipelineRuns;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// The handler of the <c>DisablePipeline</c> consequence (FDW-3864): records on the run whose end made the rule fire why the pipeline is disabled, and in the same save that disables
/// the pipeline marks its configuration, so the graph read can say it was the rule and not a person. A pipeline that is already disabled is left as it is. A save by a person never
/// carries the marker, so it clears it.
/// </summary>
public sealed class PipelineDisabler : IPipelineDisabler
{
    private readonly IPipelineFailureConfigurations _pipelines;
    private readonly IPipelineDisableRecord _record;
    private readonly TimeProvider _time;
    private readonly ILogger<PipelineDisabler> _logger;

    /// <summary>Initializes a new instance of the <see cref="PipelineDisabler"/> class.</summary>
    public PipelineDisabler(IPipelineFailureConfigurations pipelines, IPipelineDisableRecord record, TimeProvider time, ILogger<PipelineDisabler>? logger = null)
    {
        _pipelines = pipelines;
        _record = record;
        _time = time;
        _logger = logger ?? NullLogger<PipelineDisabler>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Disable(PolicyFiring<IEvaluationSubject> firing, CancellationToken cancellationToken = default)
    {
        var pipeline = firing.Subject.Name;
        if (firing.Subject.RunId is not { } runId)
        {
            return Failure.From(PipelineFailureRuleLog<PipelineDisabler>.DisableWithoutRun(_logger, pipeline));
        }

        var failures = FailuresOf(firing);
        if (failures is null)
        {
            return Failure.From(PipelineFailureRuleLog<PipelineDisabler>.FailuresNotCarried(_logger, pipeline));
        }

        var read = await _pipelines.Read(firing.Subject.SubjectId, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue))
        {
            // Only a failure is the read's failure; a cancelled read passes up as it is (FDW-6065).
            if (read.IsFailure)
            {
                return read.Caused(PipelineFailureRuleLog<PipelineDisabler>.NotRead(_logger, pipeline, read.FailureReason().Message)).PassUp();
            }

            return read.PassUp();
        }

        if (readValue is not { IsEnabled: true } graph)
        {
            return Result.Succeeded();
        }

        var written = await _record.Write(runId, pipeline, failures.Count, firing.Reason, failures, cancellationToken).ConfigureAwait(false);
        graph.DisabledByFailureRuleAt = _time.GetUtcNow();
        graph.DisabledByFailureRuleRunId = runId;
        var disabled = await _pipelines.Disable(graph, cancellationToken).ConfigureAwait(false);
        if (disabled.IsCancelled)
        {
            return disabled;
        }

        if (disabled.IsFailure)
        {
            return disabled.Caused(PipelineFailureRuleLog<PipelineDisabler>.DisableFailed(_logger, pipeline, disabled.FailureReason().Message));
        }

        _ = PipelineFailureRuleLog<PipelineDisabler>.Disabled(_logger, pipeline, failures.Count, firing.RuleNumber);
        return written;
    }

    private static List<PipelineRunOutcome>? FailuresOf(PolicyFiring<IEvaluationSubject> firing) =>
        firing.Values.TryGetValue(PipelineRunEvaluator.Failures, out var carried) && carried is string json
            ? JsonSerializer.Deserialize<List<PipelineRunOutcome>>(json)
            : null;
}
