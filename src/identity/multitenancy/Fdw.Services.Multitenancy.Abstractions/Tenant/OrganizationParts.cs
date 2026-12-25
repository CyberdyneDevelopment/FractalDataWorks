namespace Fdw.Services.Multitenancy.Abstractions;

/// <summary>The names of the parts a <see cref="NewOrganization"/> can ask to have made with the organization.</summary>
public static class OrganizationParts
{
    /// <summary>The organization's own workspace, made by the workspaces domain.</summary>
    public const string DefaultWorkspace = "DefaultWorkspace";

    /// <summary>The roles a new tenant's default organization starts with, made by the authorization domain.</summary>
    public const string StartingRoles = "StartingRoles";

    /// <summary>The roles copied from another organization of the tenant and the first administrator, made by the users domain.</summary>
    public const string Administrator = "Administrator";
}
