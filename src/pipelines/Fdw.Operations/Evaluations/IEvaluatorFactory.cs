using Fdw.Abstractions;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Configuration;

namespace Fdw.Operations.Evaluations;

/// <summary>Builds the evaluator of one evaluation type from an evaluation's configuration (FDW-9499).</summary>
/// <typeparam name="TEvaluator">The evaluator the type builds.</typeparam>
/// <typeparam name="TConfiguration">The type's configuration.</typeparam>
public interface IEvaluatorFactory<TEvaluator, TConfiguration> : IServiceFactory<TEvaluator, TConfiguration>
    where TEvaluator : IEvaluatorService
    where TConfiguration : IEvaluationImplementationConfiguration
{
}
