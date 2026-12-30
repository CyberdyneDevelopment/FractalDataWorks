using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Services.Workspaces.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>A role a workspace states itself, read from its rows.</summary>
/// <param name="role">The role's row.</param>
/// <param name="rights">The rows of the role's rights.</param>
public sealed class StatedWorkspaceRole(WorkspaceRoleConfiguration role, IReadOnlyList<WorkspaceRoleRightConfiguration> rights) : IWorkspaceRole
{
    /// <inheritdoc />
    public string Name => role.Name;

    /// <inheritdoc />
    public int Rank => role.Rank;

    /// <inheritdoc />
    public bool MayChangeWorkspace => role.MayChangeWorkspace;

    /// <inheritdoc />
    public bool MayManageMembers => role.MayManageMembers;

    /// <inheritdoc />
    /// <remarks>Owner and Steward are the only ones that do.</remarks>
    public bool HoldsEveryRight => false;

    /// <inheritdoc />
    public WorkspaceItemRights RightsOn(IWorkspaceItemType itemType)
    {
        var deciding = WorkspaceItemTypes.Governing(itemType);
        var own = rights.FirstOrDefault(right => string.Equals(right.ItemType, deciding.Name, StringComparison.Ordinal));
        if (own is not null) return Of(own);

        return !deciding.IsForMembersOnly && rights.FirstOrDefault(right => string.Equals(right.ItemType, WorkspaceRoleRights.AnyItemType, StringComparison.Ordinal)) is { } any
            ? Of(any)
            : WorkspaceItemRights.None;
    }

    private static WorkspaceItemRights Of(WorkspaceRoleRightConfiguration right) => new(right.MayView, right.MayRead, right.MayAdd, right.MayManage);
}
