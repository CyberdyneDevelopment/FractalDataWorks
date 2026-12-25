using System;
using Fdw.Services.Workspaces.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>One item of a workspace, as its list shows it.</summary>
/// <param name="Id">The item's durable id.</param>
/// <param name="Name">The item's name.</param>
/// <param name="ItemType">The item's type.</param>
/// <param name="OwnerUserId">The person who put it in the workspace or owns it, when its source knows.</param>
/// <param name="ChangedAt">When it last changed, as its source knows it: for an item the workspace links, when the link did.</param>
/// <param name="Rights">What the caller may do with it.</param>
public sealed record WorkspaceItem(Guid Id, string Name, string ItemType, Guid? OwnerUserId, DateTimeOffset ChangedAt, WorkspaceItemRights Rights);
