namespace Fdw.Services.Apps;

/// <summary>The rights the app lists ask of the caller, each judged at the scope the list is for (FDW-9996). Those for an organization are <c>OrganizationRights</c>.</summary>
internal static class AppAccessRights
{
    /// <summary>Reads the apps of a whole company.</summary>
    internal const string TenantRead = "tenants:read";

    /// <summary>Changes the apps of a whole company.</summary>
    internal const string TenantWrite = "tenants:write";
}
