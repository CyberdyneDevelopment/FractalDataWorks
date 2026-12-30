using Fdw.Abstractions;
using Fdw.Operations.Abstractions.Policies;

namespace Fdw.Operations.Policies;

/// <summary>Builds the policy of one type from its configuration (FDW-9493).</summary>
/// <typeparam name="TPolicy">The policy the factory builds.</typeparam>
/// <typeparam name="TConfiguration">The configuration of the policy type.</typeparam>
public interface IPolicyFactory<TPolicy, TConfiguration> : IServiceFactory<TPolicy, TConfiguration>
    where TPolicy : IPolicy<IEvaluationSubject>
    where TConfiguration : IPolicyImplementationConfiguration
{
}
