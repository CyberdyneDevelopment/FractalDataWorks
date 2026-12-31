using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Evaluations.PipelineRuns;

/// <summary>
/// Measures a pipeline's run for PipelineRun (FDW-3864, FDW-9496): how the pipeline's runs have been ending, counted over its history from its last change. Only the outcomes the
/// evaluation states count; a success ends the count. The newest counted failure's category and connection are measured only when it recorded them.
/// </summary>
public sealed class PipelineRunEvaluator : EvaluatorBase<PipelineRun, PipelineRunEvaluationConfiguration>
{
    /// <summary>How many runs in a row failed with an outcome the evaluation counts.</summary>
    public const string ConsecutiveFailures = "consecutiveFailures";

    /// <summary>The category of the newest counted failure.</summary>
    public const string LastFailureCategory = "lastFailureCategory";

    /// <summary>The Id of the connection the newest counted failure came from.</summary>
    public const string LastFailureConnectionId = FailedConnectionValue.Name;

    /// <summary>The failures that counted, newest first.</summary>
    public const string Failures = "failures";

    /// <summary>The fields the type measures.</summary>
    public static readonly IReadOnlyList<EvaluationField> Fields =
    [
        new EvaluationField(ConsecutiveFailures, EvaluationValueKinds.ByName("Count"), "runs", "How many runs in a row ended with an outcome the evaluation counts; a success ends the count."),
        new EvaluationField(LastFailureCategory, EvaluationValueKinds.ByName("Text"), string.Empty, "The category of the newest counted failure; absent when it carried none."),
        new EvaluationField(Failures, EvaluationValueKinds.ByName("Text"), string.Empty, "The failures that counted, newest first, for a consequence to name."),
        new EvaluationField(LastFailureConnectionId, EvaluationValueKinds.ByName("Text"), string.Empty, "The Id of the connection the newest counted failure came from; absent when it recorded none. A DisableConnection rule disables this connection."),
    ];

    private readonly IPipelineFailureConfigurations _pipelines;
    private readonly IPipelineRunHistory _history;

    /// <summary>Initializes a new instance of the <see cref="PipelineRunEvaluator"/> class.</summary>
    /// <param name="configuration">The evaluation's configuration; its factory refused one that states no outcome or an outcome a run is not counted by.</param>
    /// <param name="pipelines">Reads the pipeline, for the moment it last changed.</param>
    /// <param name="history">Reads the pipeline's runs, newest first.</param>
    /// <param name="logger">The logger.</param>
    public PipelineRunEvaluator(
        PipelineRunEvaluationConfiguration configuration, IPipelineFailureConfigurations pipelines, IPipelineRunHistory history, ILogger<PipelineRunEvaluator> logger)
        : base(configuration, logger)
    {
        _pipelines = pipelines;
        _history = history;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result<Measurement>> Measure(PipelineRun subject, CancellationToken cancellationToken = default)
    {
        var read = await _pipelines.Read(subject.SubjectId, cancellationToken).ConfigureAwait(false);
        if (read.IsCancelled)
        {
            return read.PassUp<Measurement>();
        }

        if (!read.HasSucceeded(out var readValue) || readValue is null)
        {
            return read.Caused(PipelineFailureRuleLog<EvaluatorBase<PipelineRun, PipelineRunEvaluationConfiguration>>.NotRead(Logger, subject.Name, read.NoValueReason().Message)).PassUp<Measurement>();
        }

        var stated = Configuration.Outcomes.Select(outcome => outcome.Outcome).ToHashSet(StringComparer.Ordinal);
        var counted = await PipelineFailureHistory.Count(
            _history, subject.TenantId, subject.Name, readValue.ModifyDate,
            stated.Contains(PipelineRunOutcomes.Failed.Name), stated.Contains(PipelineRunOutcomes.TimedOut.Name), cancellationToken).ConfigureAwait(false);
        if (counted.IsCancelled)
        {
            return counted.PassUp<Measurement>();
        }

        if (!counted.HasSucceeded(out var countedValue) || countedValue is null)
        {
            return counted.Caused(PipelineFailureRuleLog<EvaluatorBase<PipelineRun, PipelineRunEvaluationConfiguration>>.NotRead(Logger, subject.Name, counted.NoValueReason().Message)).PassUp<Measurement>();
        }

        return Result<Measurement>.Succeeded(Measurement.Of(Values(countedValue)));
    }

    // The newest counted failure's category and connection are reported only when it has them; a failure that carried none reports none, not a stand-in word or an older one's.
    private static Dictionary<string, object?> Values(PipelineFailureCount count)
    {
        var values = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            [ConsecutiveFailures] = count.Count,
            [Failures] = JsonSerializer.Serialize(count.Failures),
        };
        if (count.Failures is [{ Category: { } category }, ..])
        {
            values[LastFailureCategory] = category;
        }

        if (count.Failures is [{ ConnectionId: { } connectionId }, ..])
        {
            values[LastFailureConnectionId] = connectionId.ToString();
        }

        return values;
    }
}
