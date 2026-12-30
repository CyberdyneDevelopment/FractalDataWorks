namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>A type of item a workspace of this server may hold.</summary>
public class WorkspaceItemTypeDto
{
    /// <summary>Gets or sets the type's name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets whether a workspace may own an item of the type, not merely use it.</summary>
    public bool CanBeOwned { get; set; }

    /// <summary>Gets or sets whether an item of the type may be promoted into another workspace.</summary>
    public bool CanBePromoted { get; set; }

    /// <summary>Gets or sets whether an item is put in a workspace by attaching it. When false, the package that owns the type makes it in a workspace.</summary>
    public bool IsAttached { get; set; }

    /// <summary>Gets or sets whether only the owner and the members of the workspace reach the items.</summary>
    public bool IsForMembersOnly { get; set; }
}
