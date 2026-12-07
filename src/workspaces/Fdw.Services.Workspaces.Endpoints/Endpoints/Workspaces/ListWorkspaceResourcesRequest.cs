namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Addresses a workspace by name and narrows the resources it holds (FDW-9475).</summary>
public class ListWorkspaceResourcesRequest
{
    /// <summary>Gets or sets the workspace name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the relationship the rows must have, a <c>WorkspaceResourceRelationships</c> name (Owns, Uses, Produces); <see langword="null"/> lists every relationship.</summary>
    public string? Relationship { get; set; }

    /// <summary>Gets or sets the kind the rows must be, a <c>WorkspaceResourceKinds</c> name; <see langword="null"/> lists every kind.</summary>
    public string? ResourceType { get; set; }
}
