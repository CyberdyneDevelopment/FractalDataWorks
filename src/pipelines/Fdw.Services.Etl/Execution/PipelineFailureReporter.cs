using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Etl.Tracking;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// Reports a pipeline's run, when it ends, to the evaluations attached to the pipeline (FDW-3864, FDW-9496): a <see cref="PipelineRun"/> judged through
/// <see cref="IEvaluations{TSubject}"/> of pipeline runs. A PipelineRun evaluation measures the failures in a row it counts over the pipeline's history from its last change; the
/// evaluations say what that means and what follows. A pipeline that is already disabled is not reported. A run in flight is left to finish: only the pipeline's configuration changes.
/// </summary>
public sealed class PipelineFailureReporter
{
    private readonly IPipelineFailureConfigurations _pipelines;
    private readonly IExecutionTracker _tracker;
    private readonly IEvaluations<PipelineRun> _evaluations;
    private readonly TimeProvider _time;
    private readonly ILogger<PipelineFailureReporter> _logger;

    /// <summary>Initializes a new instance of the <see cref="PipelineFailureReporter"/> class.</summary>
    /// <param name="pipelines">Reads the pipeline, to leave a disabled one unreported.</param>
    /// <param name="tracker">Reads the run's record and its figures.</param>
    /// <param name="evaluations">The evaluations of pipeline runs.</param>
    /// <param name="time">The clock the moment of the judgment is read from.</param>
    /// <param name="logger">The logger.</param>
    public PipelineFailureReporter(
        IPipelineFailureConfigurations pipelines,
        IExecutionTracker tracker,
        IEvaluations<PipelineRun> evaluations,
        TimeProvider time, ILogger<PipelineFailureReporter>? logger = null)
    {
        _pipelines = pipelines;
        _tracker = tracker;
        _evaluations = evaluations;
        _time = time;
        _logger = logger ?? NullLogger<PipelineFailureReporter>.Instance;
    }

    /// <summary>Reports the pipeline's run once.</summary>
    /// <param name="pipelineId">The Id of the pipeline whose run ended.</param>
    /// <param name="pipelineName">The pipeline whose run ended.</param>
    /// <param name="executionId">The run that ended.</param>
    /// <param name="tenantId">The tenant the run belongs to.</param>
    /// <param name="scheduleName">The schedule whose fire started the run; none for a run no schedule started.</param>
    /// <param name="cancellationToken">Cancels the report.</param>
    /// <returns>Success when the evaluations were judged, whatever fired; a failure that has been logged when they could not be, or when a consequence failed.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Report(Guid pipelineId, string pipelineName, Guid executionId, Guid? tenantId, string? scheduleName, CancellationToken cancellationToken = default)
    {
        var read = await _pipelines.Read(pipelineId, cancellationToken).ConfigureAwait(false);
        if (read.IsCancelled)
        {
            return read.WithoutValue();
        }

        if (read.IsFailure)
        {
            return read.Caused(PipelineFailureRuleLog<PipelineFailureReporter>.NotRead(_logger, pipelineName, read.FailureReason().Message)).PassUp();
        }

        if (!read.HasSucceeded(out var readValue) || readValue is not { IsEnabled: true } graph)
        {
            return Result.Succeeded();
        }

        if (tenantId is not { } tenant)
        {
            return Failure.From(PipelineFailureRuleLog<PipelineFailureReporter>.NoTenant(_logger, pipelineName));
        }

        var subject = await RunOf(pipelineName, graph.Id, tenant, executionId, scheduleName, cancellationToken).ConfigureAwait(false);
        if (subject.IsCancelled) return subject.WithoutValue();
        if (!subject.HasSucceeded(out var subjectValue) || subjectValue is null)
        {
            return subject.Caused(PipelineFailureRuleLog<PipelineFailureReporter>.NotJudged(_logger, pipelineName, subject.NoValueReason().Message)).PassUp();
        }

        var judged = await _evaluations.Judge(subjectValue, cancellationToken).ConfigureAwait(false);
        if (judged.IsCancelled) return judged.WithoutValue();
        if (!judged.HasSucceeded(out var judgedValue) || judgedValue is null)
        {
            return judged.Caused(PipelineFailureRuleLog<PipelineFailureReporter>.NotJudged(_logger, pipelineName, judged.NoValueReason().Message)).PassUp();
        }

        LogFailedConsequences(judgedValue.Fired, pipelineName);
        var failed = judgedValue.Fired.Where(consequence => consequence.Result.IsFailure).ToList();
        return failed.Count == 0 ? Result.Succeeded() : failed[0].Result;
    }

    // The run as the subject of the pipeline's evaluations: its record says how and when it ended, and its stages' events what it moved. A figure its records do not hold is
    // absent, never a stand-in: no record of the run states the rows it transformed, so that fact is always absent here.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<PipelineRun>> RunOf(
        string pipelineName, Guid pipelineId, Guid tenant, Guid executionId, string? scheduleName, CancellationToken cancellationToken)
    {
        var item = await _tracker.GetItem(executionId, cancellationToken).ConfigureAwait(false);
        if (!item.HasSucceeded(out var itemValue) || itemValue is null)
        {
            return item.PassUp<PipelineRun>();
        }

        var tracking = await RunTrackingReader.Read(_tracker, executionId, cancellationToken).ConfigureAwait(false);
        if (!tracking.HasSucceeded(out var trackingValue) || trackingValue is null)
        {
            return tracking.PassUp<PipelineRun>();
        }

        var run = itemValue;
        var figures = trackingValue;
        return Result<PipelineRun>.Succeeded(new PipelineRun(
            pipelineId, pipelineName, tenant, executionId, _time.GetUtcNow(),
            run.State.Name, run.CreatedAt, run.StartedAt, run.CompletedAt,
            figures.RunTimeMs is { } ms ? TimeSpan.FromMilliseconds(ms) : null,
            figures.RowsRead, null, figures.RowsWritten, figures.RowsRejected,
            scheduleName ?? string.Empty));
    }

    // The guard sits on each result read: FDW057 cannot see a filter applied in a Where lambda.
    private void LogFailedConsequences(IReadOnlyList<EvaluationFired> fired, string pipelineName)
    {
        foreach (var consequence in fired)
        {
            if (consequence.Result.IsFailure)
            {
                _ = PipelineFailureRuleLog<PipelineFailureReporter>.ConsequenceFailed(_logger, consequence.EvaluationName, consequence.RuleNumber, pipelineName, consequence.PolicyId, consequence.Result.FailureReason().Message);
            }
        }
    }
}
