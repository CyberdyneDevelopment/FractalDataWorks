namespace Fdw.Services.Workspaces.Promotions;

/// <summary>One item of a promotion with its move prepared (FDW-8982).</summary>
/// <param name="Item">The item.</param>
/// <param name="Move">Its prepared move.</param>
public sealed record PreparedPromotionItem(PromotionItem Item, IPreparedMove Move);
