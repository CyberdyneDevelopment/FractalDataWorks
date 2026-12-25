using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Services.Workspaces.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>The roles of one workspace: Owner and Steward, which every workspace has, and those it states itself.</summary>
public static class WorkspaceRoles
{
    /// <summary>Finds a role of a workspace by its name.</summary>
    /// <param name="workspace">The workspace, with its roles and their rights loaded.</param>
    /// <param name="name">The role's name.</param>
    /// <returns>The role; <c>WorkspaceMemberRoles.NotFound</c>, which grants nothing and ranks below every role, when the workspace has none of that name.</returns>
    public static IWorkspaceRole ByName(IWorkspaceImplementationConfiguration workspace, string? name)
        => string.IsNullOrWhiteSpace(name) ? WorkspaceMemberRoles.NotFound : Named(workspace, name);

    /// <summary>Lists the names of the roles of a workspace, highest rank first.</summary>
    /// <param name="workspace">The workspace, with its roles loaded.</param>
    /// <returns>The names.</returns>
    public static IReadOnlyList<string> Names(IWorkspaceImplementationConfiguration workspace)
        => [.. WorkspaceMemberRoles.All().OrderByDescending(role => role.Rank).Select(role => role.Name)
            .Concat(Current(workspace).OrderByDescending(role => role.Rank).Select(role => role.Name))];

    /// <summary>Tells whether a role that was looked up is one.</summary>
    /// <param name="role">What <see cref="ByName"/> returned.</param>
    /// <returns>False for the role that stands for a name the workspace has no role of.</returns>
    public static bool IsKnown(IWorkspaceRole role) => !ReferenceEquals(role, WorkspaceMemberRoles.NotFound);

    /// <summary>The roles a workspace states itself, as they stand.</summary>
    /// <param name="workspace">The workspace.</param>
    /// <returns>The current rows.</returns>
    public static IEnumerable<WorkspaceRoleConfiguration> Current(IWorkspaceImplementationConfiguration workspace)
        => workspace.Roles.Where(role => role.IsCurrent && !role.IsDeleted);

    /// <summary>The rights of one role of a workspace, as they stand.</summary>
    /// <param name="workspace">The workspace.</param>
    /// <param name="role">The role's name.</param>
    /// <returns>The current rows.</returns>
    public static IReadOnlyList<WorkspaceRoleRightConfiguration> RightsOf(IWorkspaceImplementationConfiguration workspace, string role)
        => [.. workspace.RoleRights.Where(right => right.IsCurrent && !right.IsDeleted && string.Equals(right.RoleName, role, StringComparison.Ordinal))];

    /// <summary>Tells whether one role may do anything another may not, so that moving someone from the one to the other, or changing the one into the other, gives them standing.</summary>
    /// <param name="from">The role held.</param>
    /// <param name="to">The role it would be.</param>
    /// <returns>True when it ranks higher, or has any right the first does not.</returns>
    public static bool GivesMore(IWorkspaceRole from, IWorkspaceRole to)
        => to.Rank > from.Rank
           || (to.MayChangeWorkspace && !from.MayChangeWorkspace)
           || (to.MayManageMembers && !from.MayManageMembers)
           || (to.HoldsEveryRight && !from.HoldsEveryRight)
           || WorkspaceItemTypes.All().Any(itemType => from.RightsOn(itemType).With(to.RightsOn(itemType)) != from.RightsOn(itemType));

    private static IWorkspaceRole Named(IWorkspaceImplementationConfiguration workspace, string name)
    {
        var inCode = WorkspaceMemberRoles.ByName(name);
        if (!ReferenceEquals(inCode, WorkspaceMemberRoles.NotFound)) return inCode;

        var stated = Current(workspace).FirstOrDefault(role => string.Equals(role.Name, name, StringComparison.Ordinal));
        return stated is null ? inCode : new StatedWorkspaceRole(stated, RightsOf(workspace, stated.Name));
    }
}
