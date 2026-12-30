using System.Collections.Generic;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Adds a role to a workspace, or changes the one of that name to what is stated.</summary>
public class SaveWorkspaceRoleRequest
{
    /// <summary>Gets or sets the workspace name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the role's name, of at most 50 characters. Not Owner or Steward, which every workspace has.</summary>
    public string Role { get; set; } = string.Empty;

    /// <summary>Gets or sets its rank, from 1 to 39: a member may grant or change only roles at or below their own.</summary>
    public int Rank { get; set; }

    /// <summary>Gets or sets whether it may change the workspace itself.</summary>
    public bool MayChangeWorkspace { get; set; }

    /// <summary>Gets or sets whether it may add, change and remove members.</summary>
    public bool MayManageMembers { get; set; }

    /// <summary>Gets or sets everything it may do with the items of each type: a right it had and that is not stated is taken from it.</summary>
    public IList<WorkspaceRoleRightDto> Rights { get; set; } = [];
}
