using System;
using System.Linq;
using Fdw.MessageLogging;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Evaluations.PipelineRuns;

/// <summary>
/// Builds the evaluators of PipelineRun evaluations (FDW-9496). Scoped: the pipeline and its runs are read through the caller's services. An evaluation that states no outcome, or
/// an outcome a run is not counted by, is refused: none is assumed.
/// </summary>
public sealed class PipelineRunEvaluatorFactory : EvaluatorFactoryBase<PipelineRunEvaluator, PipelineRunEvaluationConfiguration>
{
    private readonly IPipelineFailureConfigurations _pipelines;
    private readonly IPipelineRunHistory _history;

    /// <summary>Initializes a new instance of the <see cref="PipelineRunEvaluatorFactory"/> class.</summary>
    /// <param name="logger">The logger the factory and its evaluators write to.</param>
    /// <param name="pipelines">Reads the pipeline an evaluator measures.</param>
    /// <param name="history">Reads the pipeline's runs.</param>
    public PipelineRunEvaluatorFactory(ILogger<PipelineRunEvaluatorFactory> logger, IPipelineFailureConfigurations pipelines, IPipelineRunHistory history)
        : base(logger)
    {
        _pipelines = pipelines;
        _history = history;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override Result<PipelineRunEvaluator> Create(PipelineRunEvaluationConfiguration configuration)
    {
        if (configuration.Outcomes.Count == 0)
        {
            return Failure.From(PipelineFailureRuleLog<EvaluatorFactoryBase<PipelineRunEvaluator, PipelineRunEvaluationConfiguration>>.OutcomesNotStated(Logger, configuration.Name));
        }

        var uncounted = configuration.Outcomes.FirstOrDefault(outcome => !PipelineRunOutcomes.All().Any(
            counted => counted.IsCounted && string.Equals(counted.Name, outcome.Outcome, StringComparison.Ordinal)));
        return uncounted is null
            ? base.Create(configuration)
            : Failure.From(PipelineFailureRuleLog<EvaluatorFactoryBase<PipelineRunEvaluator, PipelineRunEvaluationConfiguration>>.CountedOutcomeUnknown(Logger, configuration.Name, uncounted.Outcome));
    }

    /// <inheritdoc/>
    protected override PipelineRunEvaluator Build(PipelineRunEvaluationConfiguration configuration) => new(configuration, _pipelines, _history, Logger.ForOwner<PipelineRunEvaluator>());
}
