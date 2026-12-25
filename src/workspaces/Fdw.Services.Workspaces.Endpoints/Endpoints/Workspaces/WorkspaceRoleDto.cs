using System.Collections.Generic;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>A role a member may hold in a workspace, or that a template gives the workspaces made from it.</summary>
public class WorkspaceRoleDto
{
    /// <summary>Gets or sets the role's name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the role's rank: a member may grant or change only roles at or below their own.</summary>
    public int Rank { get; set; }

    /// <summary>Gets or sets whether the role may change the workspace itself.</summary>
    public bool MayChangeWorkspace { get; set; }

    /// <summary>Gets or sets whether the role may add, change and remove members.</summary>
    public bool MayManageMembers { get; set; }

    /// <summary>Gets or sets whether the role holds every right, as Owner and Steward do in every workspace. Never set on a role that is saved.</summary>
    public bool HoldsEveryRight { get; set; }

    /// <summary>Gets or sets what the role may do with the items of each type.</summary>
    public IList<WorkspaceRoleRightDto> Rights { get; set; } = [];
}
