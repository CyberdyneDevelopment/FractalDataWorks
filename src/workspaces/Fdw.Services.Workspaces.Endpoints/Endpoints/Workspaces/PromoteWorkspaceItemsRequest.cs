using System.Collections.Generic;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Promotes items from a workspace into another.</summary>
public class PromoteWorkspaceItemsRequest
{
    /// <summary>Gets or sets the name of the workspace the items are owned by.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the name of the workspace they move into.</summary>
    public string Target { get; set; } = string.Empty;

    /// <summary>Gets or sets the items.</summary>
    public List<PromoteWorkspaceItemRequest> Items { get; set; } = [];
}
