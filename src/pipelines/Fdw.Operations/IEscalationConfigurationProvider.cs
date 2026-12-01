using Fdw.Operations.Configuration;
using Fdw.Services.Abstractions;
using Fdw.Services.Data.Abstractions;

namespace Fdw.Operations;

/// <summary>Supplies the configured EscalationPolicy members.</summary>
public interface IEscalationConfigurationProvider
    : IDomainConfigurationProvider<IEscalationPolicyImplementationConfiguration>,
      IDomainMemberPageProvider<IEscalationPolicyImplementationConfiguration>
{
}
