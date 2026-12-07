using System;

namespace Fdw.Services.Workspaces;

/// <summary>One move of a thing out of a workspace into another, as the promotion record states it (FDW-8984).</summary>
/// <param name="FromWorkspaceId">The workspace the thing was promoted out of.</param>
/// <param name="ToWorkspaceId">The workspace the thing was promoted into.</param>
/// <param name="ResourceType">The thing's kind, a <c>WorkspaceResourceKinds</c> name.</param>
/// <param name="ResourceId">The thing's Id, which a promotion keeps.</param>
/// <param name="PromotedByUserId">Who promoted it.</param>
/// <param name="PromotedAt">When it was promoted.</param>
public sealed record PromotionHop(
    Guid FromWorkspaceId, Guid ToWorkspaceId, string ResourceType, Guid ResourceId, Guid PromotedByUserId, DateTimeOffset PromotedAt);
