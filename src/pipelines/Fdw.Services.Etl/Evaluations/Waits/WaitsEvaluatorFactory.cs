using Fdw.MessageLogging;
using Fdw.Operations.Evaluations;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Evaluations.Waits;

/// <summary>Builds the evaluators of Waits evaluations (FDW-9495).</summary>
public sealed class WaitsEvaluatorFactory : EvaluatorFactoryBase<WaitsEvaluator, WaitsEvaluationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="WaitsEvaluatorFactory"/> class.</summary>
    /// <param name="logger">The logger the factory and its evaluators write to.</param>
    public WaitsEvaluatorFactory(ILogger<WaitsEvaluatorFactory> logger)
        : base(logger)
    {
    }

    /// <inheritdoc/>
    protected override WaitsEvaluator Build(WaitsEvaluationConfiguration configuration) => new(configuration, Logger.ForOwner<WaitsEvaluator>());
}
