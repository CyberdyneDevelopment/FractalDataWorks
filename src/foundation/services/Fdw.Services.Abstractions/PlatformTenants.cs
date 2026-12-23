using System;
using System.Collections.Generic;

namespace Fdw.Services.Abstractions;

/// <summary>
/// The tenants that belong to the platform itself: the global tenant, the default tenant and the system tenant (FDW-9322).
/// </summary>
/// <remarks>
/// <para>
/// The database's tenant rule fixes the values (<c>security.fn_TenantFilter</c> and <c>security.fn_TenantWriteFilter</c> state them literally), so this is where code that
/// must tell a row the platform owns from a row a tenant owns compares with them. A row of the global tenant or the default tenant is shared: every identified caller reads
/// it and only the global tenant writes it. A row of the system tenant is read only from the system context. Every other tenant's row belongs to that tenant.
/// </para>
/// <para>
/// A row is the platform's by its owner, read from the row; never by a list of names kept in code.
/// </para>
/// </remarks>
public static class PlatformTenants
{
    /// <summary>The global tenant: acting in it reaches every tenant's rows but the system tenant's, and its own rows are shared.</summary>
    public static readonly Guid GlobalTenant = Guid.Parse("FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF");

    /// <summary>The default tenant: "no specific tenant", what a tenant column holds when nothing is acting in a tenant; its rows are shared.</summary>
    public static readonly Guid DefaultTenant = Guid.Parse("EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE");

    /// <summary>The system tenant: its rows are read only from the system context.</summary>
    public static readonly Guid SystemTenant = Guid.Parse("DDDDDDDD-DDDD-DDDD-DDDD-DDDDDDDDDDDD");

    /// <summary>Gets the tenants whose rows every identified caller reads: the global tenant and the default tenant.</summary>
    public static IReadOnlyList<Guid> Shared { get; } = [GlobalTenant, DefaultTenant];

    /// <summary>Says whether a tenant is one the platform owns.</summary>
    /// <param name="tenantId">The tenant that owns a row.</param>
    /// <returns>True for the global, default and system tenants; false for every other tenant.</returns>
    public static bool Owns(Guid tenantId) => tenantId == GlobalTenant || tenantId == DefaultTenant || tenantId == SystemTenant;
}
