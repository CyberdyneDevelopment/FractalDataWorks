using System;
using Fdw.Configuration;
using Fdw.Data;

namespace Fdw.Services.Workspaces;

/// <summary>Maps to <c>workspace.WorkspaceTemplateRoleRight</c>: what one role of a workspace template may do with the items of one type.</summary>
/// <remarks>A workspace made from the template gets a copy; a later change of the template changes no workspace.</remarks>
[GenerateMapper]
public sealed partial class WorkspaceTemplateRoleRightConfiguration : IGenericConfiguration
{
    /// <summary>Gets or sets the durable logical identity.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the row's name: the role and the item type.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the name of the role.</summary>
    public string RoleName { get; set; } = string.Empty;

    /// <summary>Gets or sets the item type, or <c>WorkspaceRoleRights.AnyItemType</c> for every type the role has no row of its own for.</summary>
    public string ItemType { get; set; } = string.Empty;

    /// <summary>Gets or sets whether the items are listed to the role.</summary>
    public bool MayView { get; set; }

    /// <summary>Gets or sets whether the role may read what an item holds.</summary>
    public bool MayRead { get; set; }

    /// <summary>Gets or sets whether the role may put an item in the workspace.</summary>
    public bool MayAdd { get; set; }

    /// <summary>Gets or sets whether the role may change an item or take it out of the workspace.</summary>
    public bool MayManage { get; set; }

    /// <summary>Gets or sets the optional tenant scope.</summary>
    public Guid? TenantId { get; set; }

    /// <summary>Gets or sets the optional row-level visibility group.</summary>
    public Guid? VisibilityGroupId { get; set; }

    /// <summary>Gets or sets whether this is the current active version of the row.</summary>
    public bool IsCurrent { get; set; } = true;

    /// <summary>Gets or sets whether the row has been soft-deleted.</summary>
    public bool IsDeleted { get; set; }

    /// <summary>Gets or sets the original creation date from the source system.</summary>
    public DateTimeOffset? SrcCreateDate { get; set; }

    /// <summary>Gets or sets the timestamp when the row was created.</summary>
    public DateTimeOffset CreateDate { get; set; }

    /// <summary>Gets or sets the database user who created the row.</summary>
    public string CreateBy { get; set; } = string.Empty;

    /// <summary>Gets or sets the application user on whose behalf the row was created.</summary>
    public string CreateOnBehalfOf { get; set; } = string.Empty;

    /// <summary>Gets or sets the timestamp when the row was last modified.</summary>
    public DateTimeOffset ModifyDate { get; set; }

    /// <summary>Gets or sets the database user who last modified the row.</summary>
    public string ModifyBy { get; set; } = string.Empty;

    /// <summary>Gets or sets the application user on whose behalf the row was last modified.</summary>
    public string ModifyOnBehalfOf { get; set; } = string.Empty;
}
