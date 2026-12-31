using Fdw.MessageLogging;
using Fdw.Operations.Evaluations;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Evaluations.ComponentIo;

/// <summary>Builds the evaluators of ComponentIo evaluations (FDW-9496).</summary>
public sealed class ComponentIoEvaluatorFactory : EvaluatorFactoryBase<ComponentIoEvaluator, ComponentIoEvaluationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="ComponentIoEvaluatorFactory"/> class.</summary>
    /// <param name="logger">The logger the factory and its evaluators write to.</param>
    public ComponentIoEvaluatorFactory(ILogger<ComponentIoEvaluatorFactory> logger)
        : base(logger)
    {
    }

    /// <inheritdoc/>
    protected override ComponentIoEvaluator Build(ComponentIoEvaluationConfiguration configuration) => new(configuration, Logger.ForOwner<ComponentIoEvaluator>());
}
