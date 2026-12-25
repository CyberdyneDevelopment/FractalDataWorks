namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Addresses a role of a workspace.</summary>
public class WorkspaceRoleRequest
{
    /// <summary>Gets or sets the workspace name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the role's name.</summary>
    public string Role { get; set; } = string.Empty;
}
