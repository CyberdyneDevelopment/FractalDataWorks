using System;
using Fdw.Configuration;
using Fdw.Data;

namespace Fdw.Services.Workspaces;

/// <summary>
/// Maps to <c>workspace.WorkspacePromotion</c> — the record that one item was promoted into this workspace (FDW-8982).
/// </summary>
/// <remarks>
/// A child of the target workspace, as <see cref="WorkspaceResourceConfiguration"/> is, written in the unit that moves the item. The item keeps its
/// Id when it moves, so this row is the only trace of where it came from: the workspace it left, its kind and Id, its label as it was named then, who
/// promoted it and when. Nothing here is defaulted; the promotion states every value.
/// </remarks>
[GenerateMapper]
public sealed partial class WorkspacePromotionConfiguration : IGenericConfiguration
{
    /// <summary>Gets or sets the durable logical identity.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the row name, which is the promoted item's label when it moved.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the Id of the workspace the item left.</summary>
    public Guid FromWorkspaceId { get; set; }

    /// <summary>Gets or sets the kind of the promoted item, a <c>WorkspaceResourceKinds</c> name.</summary>
    public string ResourceType { get; set; } = string.Empty;

    /// <summary>Gets or sets the promoted item's logical identity, which the move does not change.</summary>
    public Guid ResourceId { get; set; }

    /// <summary>Gets or sets the user who promoted it.</summary>
    public Guid PromotedByUserId { get; set; }

    /// <summary>Gets or sets when it was promoted.</summary>
    public DateTimeOffset PromotedAt { get; set; }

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
