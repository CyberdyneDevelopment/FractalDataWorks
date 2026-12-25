using Fdw.Abstractions;
using Fdw.Services.Abstractions;

namespace Fdw.Services.Tenants;

/// <summary>The factory a tenant type names. A type is read as configuration and builds no service, so nothing implements it.</summary>
public interface ITenantTypeFactory : IServiceFactory<IGenericService, IServiceConfiguration>
{
}
