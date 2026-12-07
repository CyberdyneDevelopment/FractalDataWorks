using System;
namespace Fdw.Services.Workspaces.Promotions;

/// <summary>One item a person asks to promote: its kind by name and its Id (FDW-8982).</summary>
/// <param name="Kind">The resource kind, a <c>WorkspaceResourceKinds</c> name.</param>
/// <param name="Id">The item's Id, which the move does not change.</param>
public sealed record PromotionItemRequest(string Kind, Guid Id);
