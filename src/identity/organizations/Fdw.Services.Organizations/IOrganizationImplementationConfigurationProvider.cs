using Fdw.Services.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;

namespace Fdw.Services.Organizations;

/// <summary>Supplies the organization implementation's own configuration to the domain that registers it.</summary>
public interface IOrganizationImplementationConfigurationProvider
    : IImplementationConfigurationProvider<IOrganizationImplementationConfiguration>
{
}
