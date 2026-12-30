using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Configuration;
using Fdw.ServiceTypes;

namespace Fdw.Operations.Evaluations;

/// <summary>Builds the evaluator of a configured evaluation (FDW-9499), through the factory its type's option registered.</summary>
public interface IEvaluationServiceProvider
    : IDomainServiceProvider<IEvaluatorService, IEvaluationImplementationConfiguration>
{
}
