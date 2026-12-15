using System;
namespace Fdw.Services.Workspaces.Promotions;

/// <summary>One item a mover is asked to prepare a move of (FDW-8982).</summary>
/// <param name="Source">The workspace the item is owned by, as read.</param>
/// <param name="Target">The workspace it moves into, as read.</param>
/// <param name="ItemId">The item's Id.</param>
public sealed record PromotionMoveRequest(IWorkspaceImplementationConfiguration Source, IWorkspaceImplementationConfiguration Target, Guid ItemId);
