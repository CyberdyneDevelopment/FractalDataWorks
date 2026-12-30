using System;

namespace Fdw.Services.Workspaces.Promotions;

/// <summary>One item's promotion as it was recorded: the item, the two workspaces, who promoted it and when (FDW-8982).</summary>
/// <param name="Id">The record's Id.</param>
/// <param name="Label">The item's name when it was promoted.</param>
/// <param name="FromWorkspaceId">The workspace the item left.</param>
/// <param name="ToWorkspaceId">The workspace the item moved into, which the record hangs from.</param>
/// <param name="ResourceType">The item's kind, a name in the workspace resource kinds.</param>
/// <param name="ResourceId">The item's Id, which a promotion does not change.</param>
/// <param name="PromotedByUserId">Who promoted it.</param>
/// <param name="PromotedAt">When it was promoted.</param>
public sealed record WorkspacePromotionRecord(
    Guid Id, string Label, Guid FromWorkspaceId, Guid ToWorkspaceId, string ResourceType, Guid ResourceId, Guid PromotedByUserId, DateTimeOffset PromotedAt);
