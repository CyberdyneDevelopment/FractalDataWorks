namespace Fdw.Services.Workspaces.Abstractions;

/// <summary>Names used in the rights of a role.</summary>
public static class WorkspaceRoleRights
{
    /// <summary>
    /// The item type a right states to cover every type the role has no right of its own for. It never covers a type that is for the workspace's members only: a role
    /// reaches those by name.
    /// </summary>
    public const string AnyItemType = "Any";
}
