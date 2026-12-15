using System;
using Fdw.Services.Workspaces.Abstractions;

namespace Fdw.Services.Workspaces.Promotions;

/// <summary>One item of a promotion, its kind resolved (FDW-8982).</summary>
/// <param name="Kind">The registered resource kind.</param>
/// <param name="Id">The item's Id.</param>
public sealed record PromotionItem(IWorkspaceResourceKind Kind, Guid Id);
