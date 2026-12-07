using System.Collections.Generic;

namespace Fdw.Services.Workspaces.Promotions;

/// <summary>What a person asks of <see cref="IWorkspacePromotion.Promote"/>: the workspace to move into and the items to move (FDW-8982).</summary>
/// <param name="Target">The name of the workspace the items move into.</param>
/// <param name="Items">The items to move, each stated once.</param>
public sealed record PromotionRequest(string Target, IReadOnlyList<PromotionItemRequest> Items);
