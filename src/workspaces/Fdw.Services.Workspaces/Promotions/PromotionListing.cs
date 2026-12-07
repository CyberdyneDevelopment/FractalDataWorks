using System.Collections.Generic;

namespace Fdw.Services.Workspaces.Promotions;

/// <summary>What a workspace received by promotion and what it handed on (FDW-8982).</summary>
/// <param name="Arrived">The records of the items promoted into the workspace.</param>
/// <param name="Left">The records of the items promoted out of the workspace.</param>
public sealed record PromotionListing(IReadOnlyList<WorkspacePromotionRecord> Arrived, IReadOnlyList<WorkspacePromotionRecord> Left);
