using Fdw.Operations.Abstractions.Policies;
using Fdw.ServiceTypes;

namespace Fdw.Operations.Policies;

/// <summary>Builds a configured policy by its Id or name (FDW-9493), through the factory its type's option registered.</summary>
public interface IPolicyServiceProvider
    : IDomainServiceProvider<IPolicy<IEvaluationSubject>, IPolicyImplementationConfiguration>
{
}
