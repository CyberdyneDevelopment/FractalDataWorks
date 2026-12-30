using Fdw.Services.Workspaces.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>What a role may do with the items of one type, as a request states it.</summary>
/// <param name="ItemType">The item type, or <see cref="WorkspaceRoleRights.AnyItemType"/>.</param>
/// <param name="Rights">What it may do.</param>
public sealed record StatedRoleRight(string ItemType, WorkspaceItemRights Rights);
