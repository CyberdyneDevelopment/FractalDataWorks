using Fdw.Operations.Configuration;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Operations;

/// <summary>The evaluations of a tenant, by name or Id (FDW-3936): the domain provider; the implementation provider is registered under each evaluation type.</summary>
public interface IEvaluationConfigurationProvider
    : IDomainConfigurationProvider<IEvaluationImplementationConfiguration>,
      IDomainMemberPageProvider<IEvaluationImplementationConfiguration>
{
}
