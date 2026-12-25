namespace Fdw.Services.Workspaces;

/// <summary>Which of a workspace's items to list.</summary>
/// <param name="ItemType">The item type's name.</param>
/// <param name="Search">Text the item's name contains; <see langword="null"/> for every item.</param>
/// <param name="Skip">How many items precede the page.</param>
/// <param name="Take">The most items the page holds.</param>
public sealed record WorkspaceItemsQuery(string ItemType, string? Search, int Skip, int Take);
