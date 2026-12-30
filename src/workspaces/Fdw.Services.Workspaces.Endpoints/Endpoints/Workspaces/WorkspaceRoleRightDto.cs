namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>What may be done with the items of one type in a workspace.</summary>
public class WorkspaceRoleRightDto
{
    /// <summary>Gets or sets the item type; <c>Any</c>, in the rights of a role, for every type the role has no right of its own for.</summary>
    public string ItemType { get; set; } = string.Empty;

    /// <summary>Gets or sets whether the items are listed.</summary>
    public bool MayView { get; set; }

    /// <summary>Gets or sets whether what an item holds may be read: a data set's rows, a document's file.</summary>
    public bool MayRead { get; set; }

    /// <summary>Gets or sets whether an item may be put in the workspace.</summary>
    public bool MayAdd { get; set; }

    /// <summary>Gets or sets whether an item may be changed or taken out of the workspace.</summary>
    public bool MayManage { get; set; }
}
