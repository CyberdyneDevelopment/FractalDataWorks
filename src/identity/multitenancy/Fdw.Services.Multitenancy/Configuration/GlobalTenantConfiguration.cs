using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data;

namespace Fdw.Services.Multitenancy.Configuration;

/// <summary>The configuration of the one home tenant, whose members may act as any tenant. Maps to <c>tenant.GlobalTenantConfiguration</c>, keyed to its domain row in <c>tenant.Tenants</c>.</summary>
[ExcludeFromCodeCoverage]
[GenerateMapper]
[ManagedConfiguration(ServiceCategory = "Tenant", ServiceType = "Global")]
public sealed partial class GlobalTenantConfiguration : TenantImplementationConfigurationBase
{
}
