using Fdw.Services.Workspaces.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>What a source of a workspace's items is asked for: one page of the items of its type.</summary>
/// <param name="Workspace">The workspace. The caller may list its items of the type.</param>
/// <param name="Rights">What the caller may do with the items of the type, before anything an item itself decides.</param>
/// <param name="Search">Text the item's name contains, whatever its case; <see langword="null"/> for every item.</param>
/// <param name="Skip">How many items precede the page.</param>
/// <param name="Take">The most items the page holds.</param>
public sealed record WorkspaceItemsAsked(IWorkspaceImplementationConfiguration Workspace, WorkspaceItemRights Rights, string? Search, int Skip, int Take);
