using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data;

namespace Fdw.Services.Multitenancy.Configuration;

/// <summary>The configuration of a tenant of the platform that no user switches into. Maps to <c>tenant.SystemTenantConfiguration</c>, keyed to its domain row in <c>tenant.Tenants</c>.</summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
[ManagedConfiguration(ServiceCategory = "Tenant", ServiceType = "System")]
public sealed partial class SystemTenantConfiguration : TenantImplementationConfigurationBase
{
}
