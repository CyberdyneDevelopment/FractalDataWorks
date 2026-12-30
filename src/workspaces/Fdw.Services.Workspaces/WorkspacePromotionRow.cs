using System;
using System.Diagnostics.CodeAnalysis;
using Fdw.Configuration;
using Fdw.Data;

namespace Fdw.Services.Workspaces;

/// <summary>
/// The columns of one <c>workspace.WorkspacePromotion</c> row that say what moved and between which workspaces (FDW-8982).
/// </summary>
/// <remarks>
/// <see cref="WorkspacePromotionConfiguration"/> is the row as a child of the workspace it moved into and carries no workspace of its own. Asking what left a
/// workspace starts from the other side, so the Id of the workspace that holds the row is read from the row itself.
/// </remarks>
[ExcludeFromCodeCoverage]
[GenerateMapper]
public sealed partial class WorkspacePromotionRow : IGenericConfiguration
{
    /// <summary>Gets or sets the durable Id of the record.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the promoted item's label when it moved.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Gets or sets the Id of the workspace the item left.</summary>
    public Guid FromWorkspaceId { get; set; }

    /// <summary>Gets or sets the kind of the promoted item.</summary>
    public string ResourceType { get; set; } = string.Empty;

    /// <summary>Gets or sets the promoted item's Id.</summary>
    public Guid ResourceId { get; set; }

    /// <summary>Gets or sets the user who promoted it.</summary>
    public Guid PromotedByUserId { get; set; }

    /// <summary>Gets or sets when it was promoted.</summary>
    public DateTimeOffset PromotedAt { get; set; }

    /// <summary>Gets or sets the durable Id of the workspace the item moved into, which holds the record.</summary>
    public Guid WorkspaceConfigurationId { get; set; }

    /// <summary>Gets or sets a value indicating whether this is the current version.</summary>
    public bool IsCurrent { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether the row is deleted.</summary>
    public bool IsDeleted { get; set; }
}
