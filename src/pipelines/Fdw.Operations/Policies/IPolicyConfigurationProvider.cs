using Fdw.Operations.Abstractions.Policies;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Operations.Policies;

/// <summary>The policy domain's configuration (FDW-9493): <c>workflow.Policy</c>, and each type's own table through the implementation provider its option registers.</summary>
public interface IPolicyConfigurationProvider
    : IDomainConfigurationProvider<IPolicyImplementationConfiguration>,
      IDomainMemberPageProvider<IPolicyImplementationConfiguration>
{
}
