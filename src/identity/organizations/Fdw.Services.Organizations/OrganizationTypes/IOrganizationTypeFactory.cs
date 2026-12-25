using Fdw.Abstractions;
using Fdw.Services.Abstractions;

namespace Fdw.Services.Organizations;

/// <summary>The factory a organization type names. A type is read as configuration and builds no service, so nothing implements it.</summary>
public interface IOrganizationTypeFactory : IServiceFactory<IGenericService, IServiceConfiguration>
{
}
