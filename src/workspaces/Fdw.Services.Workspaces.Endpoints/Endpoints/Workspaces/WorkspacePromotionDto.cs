using System;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>One item's promotion as it was recorded.</summary>
public class WorkspacePromotionDto
{
    /// <summary>Gets or sets the record's Id.</summary>
    public Guid Id { get; set; }

    /// <summary>Gets or sets the item's name when it was promoted.</summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>Gets or sets the workspace the item left.</summary>
    public Guid FromWorkspaceId { get; set; }

    /// <summary>Gets or sets the workspace the item moved into.</summary>
    public Guid ToWorkspaceId { get; set; }

    /// <summary>Gets or sets the item's kind.</summary>
    public string ResourceType { get; set; } = string.Empty;

    /// <summary>Gets or sets the item's Id, which the promotion did not change.</summary>
    public Guid ResourceId { get; set; }

    /// <summary>Gets or sets who promoted it.</summary>
    public Guid PromotedByUserId { get; set; }

    /// <summary>Gets or sets when it was promoted.</summary>
    public DateTimeOffset PromotedAt { get; set; }
}
