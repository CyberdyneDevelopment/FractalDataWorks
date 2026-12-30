using System;
using Fdw.Services.Abstractions;

namespace Fdw.Data.DataSets.Abstractions;

/// <summary>
/// The tenants whose rows, with no organisation narrowing them, every identified caller can read in every tenant. This mirrors
/// <c>security.fn_TenantFilter</c> ("Shared rows: owned by the global or the default tenant, no visibility group") in ConfigurationDb, which is
/// where the rule is enforced; the category scope rule has to know which categories everyone can read.
/// </summary>
public static class SharedTenants
{
    /// <summary>Says whether a tenant's rows with no organisation are readable by everyone.</summary>
    /// <param name="tenantId">The tenant.</param>
    /// <returns>True for the global tenant and the default tenant.</returns>
    public static bool Shares(Guid tenantId) => tenantId == PlatformTenants.GlobalTenant || tenantId == PlatformTenants.DefaultTenant;
}
