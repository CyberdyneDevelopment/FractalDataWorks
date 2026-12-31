using System;
using System.Collections.Generic;
using Fdw.Services.Abstractions;

namespace Fdw.Services.Messaging;

/// <summary>
/// Who is acting on an alert, taken from the authentication context (FDW-2420).
/// </summary>
/// <param name="UserId">The signed-in person.</param>
/// <param name="Permissions">The permissions the person holds, which decide whether an action that needs one is theirs to take.</param>
/// <param name="TenantId">The tenant the person acts in; null when they act in none.</param>
internal readonly record struct AlertCaller(Guid UserId, IReadOnlyList<string> Permissions, Guid? TenantId)
{
    /// <summary>Says whether the person acts for the company that owns an alert: in its tenant, or in the global tenant, which reaches every tenant's.</summary>
    /// <param name="alertTenant">The tenant of the alert.</param>
    /// <returns><c>true</c> when what stands on the alert for everyone is theirs to change, and to be told who did it.</returns>
    public bool ActsFor(Guid alertTenant) => TenantId is { } acting && (acting == alertTenant || acting == PlatformTenants.GlobalTenant);
}
