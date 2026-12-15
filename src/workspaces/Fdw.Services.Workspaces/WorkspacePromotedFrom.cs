using System;

namespace Fdw.Services.Workspaces;

/// <summary>Where a promoted thing came from, as far as the reader may be told (FDW-8984).</summary>
/// <remarks>
/// When the reader may not view the workspace the thing was promoted out of, the answer says only that it was promoted: every member is null (<see cref="Hidden"/>),
/// so nothing is said about a workspace, a person or a time the reader may not see. The answer itself is null only when the thing was never promoted.
/// </remarks>
/// <param name="WorkspaceId">The workspace it was promoted out of; null when the reader may not view that workspace, which is then not named.</param>
/// <param name="WorkspaceName">That workspace's name; null with <paramref name="WorkspaceId"/>.</param>
/// <param name="PromotedByUserId">Who promoted it; null with <paramref name="WorkspaceId"/>.</param>
/// <param name="PromotedByName">Who promoted it, by name; null with <paramref name="WorkspaceId"/>, and null when the account no longer resolves, never empty.</param>
/// <param name="PromotedAt">When it was promoted; null with <paramref name="WorkspaceId"/>.</param>
public sealed record WorkspacePromotedFrom(Guid? WorkspaceId, string? WorkspaceName, Guid? PromotedByUserId, string? PromotedByName, DateTimeOffset? PromotedAt)
{
    /// <summary>Gets the answer for a source workspace the reader may not view: promoted, and nothing more.</summary>
    public static WorkspacePromotedFrom Hidden { get; } = new(null, null, null, null, null);
}
