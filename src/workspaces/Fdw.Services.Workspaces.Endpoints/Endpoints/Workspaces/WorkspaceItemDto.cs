using System;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>One item of a workspace.</summary>
public class WorkspaceItemDto
{
    /// <summary>Gets or sets the item's durable id.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the item's name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the item's type.</summary>
    public string ItemType { get; set; } = string.Empty;

    /// <summary>Gets or sets the person who put it in the workspace or owns it; null when that is not known.</summary>
    public Guid? OwnerUserId { get; set; }

    /// <summary>Gets or sets when it last changed; for an item the workspace links, when the link did.</summary>
    public DateTimeOffset ChangedAt { get; set; }

    /// <summary>Gets or sets whether the caller may read what it holds.</summary>
    public bool MayRead { get; set; }

    /// <summary>Gets or sets whether the caller may change it or take it out of the workspace.</summary>
    public bool MayManage { get; set; }
}
