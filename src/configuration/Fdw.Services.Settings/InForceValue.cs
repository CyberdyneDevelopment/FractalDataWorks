using Fdw.Services.Settings.Configuration;

namespace Fdw.Services.Settings;

/// <summary>
/// The platform and tenant part of the rule every inherited setting follows (FDW-1579), in one place for <see cref="InheritedSettings"/> and for a service that
/// reads one setting for a tenant without a scope (FDW-7988): the platform's value applies unless the tenant states its own, and the tenant's own is not read
/// when the platform locked the setting.
/// </summary>
/// <param name="Value">The value in force.</param>
/// <param name="SetAt">The level whose row states it.</param>
/// <param name="LockedAt">The level that locked it, or null.</param>
internal sealed record InForceValue(string Value, string SetAt, string? LockedAt)
{
    /// <summary>Walks from the platform's row to the tenant's.</summary>
    /// <param name="server">The platform's active row of the setting.</param>
    /// <param name="tenant">The tenant's active row of the setting, or null when it states none.</param>
    /// <returns>The value in force at the tenant level.</returns>
    internal static InForceValue Of(IServerSettingImplementationConfiguration server, ITenantSettingImplementationConfiguration? tenant)
    {
        if (server.IsLocked)
        {
            return new InForceValue(server.SettingValue, SettingScope.PlatformLevel, SettingScope.PlatformLevel);
        }

        return tenant is null
            ? new InForceValue(server.SettingValue, SettingScope.PlatformLevel, null)
            : new InForceValue(tenant.SettingValue, SettingScope.TenantLevel, tenant.IsLocked ? SettingScope.TenantLevel : null);
    }
}
