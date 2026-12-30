namespace Fdw.Services.Multitenancy.Abstractions;

/// <summary>The names of the parts a <see cref="NewTenant"/> can ask to have made with the tenant.</summary>
public static class TenantParts
{
    /// <summary>The tenant's default organization, made by the organization domain.</summary>
    public const string DefaultOrganization = "DefaultOrganization";

    /// <summary>The membership and role of the first administrator, made by the users domain.</summary>
    public const string Administrator = "Administrator";
}
