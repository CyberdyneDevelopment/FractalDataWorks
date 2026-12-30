namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Addresses an item type of a workspace.</summary>
public class WorkspaceItemTypeRequest
{
    /// <summary>Gets or sets the workspace name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the item type's name.</summary>
    public string ItemType { get; set; } = string.Empty;
}
