using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Workspaces.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>
/// What a caller holds in one workspace, worked out once so every question (and the choice between a
/// 404 and a 403) is answered from the same facts.
/// </summary>
/// <param name="WorkspaceId">The workspace's durable Id, which names its own permissions.</param>
/// <param name="IsOwner">Whether the caller owns the workspace.</param>
/// <param name="Permissions">The permissions baked into the caller's token.</param>
/// <param name="Roles">The roles of the caller's memberships that are in effect in this workspace; a membership whose role the workspace does not have counts for nothing.</param>
/// <param name="Visibility">The workspace's visibility.</param>
public sealed record WorkspaceStanding(
    Guid WorkspaceId,
    bool IsOwner,
    IReadOnlyCollection<string> Permissions,
    IReadOnlyList<IWorkspaceRole> Roles,
    IWorkspaceVisibility Visibility)
{
    /// <summary>
    /// Gets a value indicating whether the caller's own standing lets them change the workspace: they own it, or a membership that is in effect has a role that
    /// changes it. No platform permission counts here.
    /// </summary>
    public bool WritesByStanding => IsOwner || Roles.Any(role => role.MayChangeWorkspace);

    /// <summary>
    /// Gets a value indicating whether the caller may view the workspace with no part in it: they hold <c>workspaces:read</c>, <c>workspaces:query</c> or a permission for
    /// this one, or it is open.
    /// </summary>
    public bool ViewsByPermissionOrOpenness
        => Holds("workspaces:read") || Holds("workspaces:query") || HoldsForThis(WorkspacePermissionNames.ViewAction)
           || HoldsForThis(WorkspacePermissionNames.QueryAction) || Visibility.GrantsView;

    /// <summary>What the caller may do with the items of a type by their own standing: as the owner, or by the roles they hold.</summary>
    /// <param name="itemType">The item type.</param>
    /// <returns>The rights. No platform permission counts here, so this answers what the caller may do as one of the workspace's own (FDW-7990).</returns>
    public WorkspaceItemRights RightsByStanding(IWorkspaceItemType itemType)
        => IsOwner ? WorkspaceItemRights.All : Roles.Aggregate(WorkspaceItemRights.None, (rights, role) => rights.With(role.RightsOn(itemType)));

    /// <summary>What the caller may do with the items of a type: by their own standing, and, unless the type is for members only, by a platform permission or because the workspace is open.</summary>
    /// <param name="itemType">The item type; a part is decided as the type it is a part of.</param>
    /// <returns>The rights.</returns>
    /// <remarks>Openness never gives more than the list of the items, so a principal confined to one workspace cannot read another's rows just because it is open (FDW-876).</remarks>
    public WorkspaceItemRights RightsOn(IWorkspaceItemType itemType)
    {
        var standing = RightsByStanding(itemType);
        if (WorkspaceItemTypes.Governing(itemType).IsForMembersOnly) return standing;

        var writes = Holds("workspaces:write");
        return standing.With(new WorkspaceItemRights(
            ViewsByPermissionOrOpenness, Holds("workspaces:query") || HoldsForThis(WorkspacePermissionNames.QueryAction), writes, writes));
    }

    /// <summary>
    /// Whether the caller holds <paramref name="permission"/>, as <see cref="PermissionCoverage"/> decides: the exact permission, the
    /// resource's wildcard, or the all-resources wildcard -- the test the platform's own gate applies.
    /// </summary>
    /// <param name="permission">A platform permission, e.g. <c>workspaces:read</c>.</param>
    /// <returns><c>true</c> when the caller holds it.</returns>
    public bool Holds(string permission)
        => PermissionCoverage.Covers(Permissions, permission);

    /// <summary>
    /// Whether the caller holds the permission for this one workspace: <c>workspaces/{id}:{action}</c>,
    /// or its wildcard <c>workspaces/{id}:*</c>.
    /// </summary>
    /// <param name="action">The action, <see cref="WorkspacePermissionNames.ViewAction"/> or <see cref="WorkspacePermissionNames.QueryAction"/>.</param>
    /// <returns><c>true</c> when the caller holds it.</returns>
    /// <remarks>
    /// Granted to roles like any other permission, so access to a single workspace can be given without
    /// a membership and without the platform-wide permission. Keyed by the workspace's Id, not its name
    /// (FDW-937): names are unique only within a tenant while permission names are unique across all of
    /// them, and a name-keyed permission would reveal another tenant's workspace.
    /// </remarks>
    public bool HoldsForThis(string action)
        => Permissions.Contains(WorkspacePermissionNames.For(WorkspaceId, action), StringComparer.OrdinalIgnoreCase)
           || Permissions.Contains(WorkspacePermissionNames.For(WorkspaceId, "*"), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Whether the caller may grant, change or remove <paramref name="role"/>: the owner and holders of
    /// <c>workspaces:members</c> may handle every role; a member may handle only roles at or below the
    /// highest rank they hold through a role that manages members (FDW-1071).
    /// </summary>
    /// <param name="role">The role being granted, or the role a member holds now.</param>
    /// <returns><c>true</c> when the caller stands at or above it.</returns>
    public bool Outranks(IWorkspaceRole role)
        => IsOwner || Holds(WorkspacePermissionNames.ManageMembers)
           || Roles.Any(held => held.MayManageMembers && held.Rank >= role.Rank);
}
