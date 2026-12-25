namespace Fdw.Services.Workspaces.Abstractions;

/// <summary>A role someone holds in a workspace: one of the two every workspace has, or one the workspace states itself.</summary>
public interface IWorkspaceRole
{
    /// <summary>Gets the role's name, which <c>workspace.WorkspaceMember.MemberRole</c> stores.</summary>
    string Name { get; }

    /// <summary>Gets the role's rank: a member may grant or change only roles at or below their own.</summary>
    int Rank { get; }

    /// <summary>Gets a value indicating whether the role may change the workspace itself: its settings, its map, its notes and its declared relationships.</summary>
    bool MayChangeWorkspace { get; }

    /// <summary>Gets a value indicating whether the role may add, change and remove the members of the workspace.</summary>
    bool MayManageMembers { get; }

    /// <summary>Gets a value indicating whether the role holds every right in the workspace, and so decides which roles there are and what each may do.</summary>
    bool HoldsEveryRight { get; }

    /// <summary>What the role may do with the items of a type.</summary>
    /// <param name="itemType">The item type; a part is asked about as the type it is a part of.</param>
    /// <returns>The rights.</returns>
    WorkspaceItemRights RightsOn(IWorkspaceItemType itemType);
}
