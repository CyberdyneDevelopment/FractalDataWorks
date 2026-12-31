using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Configuration;
using Fdw.Results;
using Fdw.Services;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Evaluations;

/// <summary>
/// The base of an evaluation type's factory (FDW-9499): a configuration of another type is refused by <see cref="ServiceFactoryBase{TService, TConfiguration}"/>, and the built
/// evaluator is logged at Debug.
/// </summary>
/// <typeparam name="TEvaluator">The evaluator the type builds.</typeparam>
/// <typeparam name="TConfiguration">The type's configuration.</typeparam>
public abstract class EvaluatorFactoryBase<TEvaluator, TConfiguration> : ServiceFactoryBase<TEvaluator, TConfiguration>, IEvaluatorFactory<TEvaluator, TConfiguration>
    where TEvaluator : IEvaluatorService
    where TConfiguration : IEvaluationImplementationConfiguration
{
    /// <summary>Initializes a new instance of the <see cref="EvaluatorFactoryBase{TEvaluator, TConfiguration}"/> class.</summary>
    /// <param name="logger">The logger the factory and the evaluators it builds write to.</param>
    protected EvaluatorFactoryBase(ILogger<EvaluatorFactoryBase<TEvaluator, TConfiguration>> logger)
        : base(logger)
    {
        Logger = logger;
    }

    /// <summary>Gets the logger the built evaluator writes to.</summary>
    protected ILogger<EvaluatorFactoryBase<TEvaluator, TConfiguration>> Logger { get; }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override Result<TEvaluator> Create(TConfiguration configuration)
    {
        var built = Build(configuration);
        EvaluationLog<EvaluatorFactoryBase<TEvaluator, TConfiguration>>.EvaluatorBuilt(Logger, configuration.Implementation, configuration.Name, configuration.Id);
        return Result<TEvaluator>.Succeeded(built);
    }

    /// <summary>Builds the evaluator.</summary>
    /// <param name="configuration">The evaluation's configuration, of this type.</param>
    /// <returns>The evaluator.</returns>
    protected abstract TEvaluator Build(TConfiguration configuration);
}
