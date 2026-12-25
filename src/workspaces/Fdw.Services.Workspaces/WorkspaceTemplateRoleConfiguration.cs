using System;
using Fdw.Configuration;
using Fdw.Data;

namespace Fdw.Services.Workspaces;

/// <summary>Maps to <c>workspace.WorkspaceTemplateRole</c>: a role of a workspace template other than Owner and Steward.</summary>
/// <remarks>A workspace made from the template gets a copy; a later change of the template changes no workspace.</remarks>
[GenerateMapper]
public sealed partial class WorkspaceTemplateRoleConfiguration : IGenericConfiguration
{
    /// <summary>Gets or sets the durable logical identity.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the role's name, which a member's row states.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the role's rank: a member may grant or change only roles at or below their own. Below the rank of Steward.</summary>
    public int Rank { get; set; }

    /// <summary>Gets or sets whether the role may change the workspace itself: its settings, its map, its notes and its declared relationships.</summary>
    public bool MayChangeWorkspace { get; set; }

    /// <summary>Gets or sets whether the role may add, change and remove the members of the workspace.</summary>
    public bool MayManageMembers { get; set; }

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
