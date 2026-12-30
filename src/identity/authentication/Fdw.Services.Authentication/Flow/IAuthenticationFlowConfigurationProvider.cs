using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Services.Authentication.Flow;

/// <summary>Supplies the AuthenticationFlow domain configuration.</summary>
public interface IAuthenticationFlowConfigurationProvider
    : IDomainConfigurationProvider<IAuthenticationFlowImplementationConfiguration>,
      IDomainMemberPageProvider<IAuthenticationFlowImplementationConfiguration>
{
}
