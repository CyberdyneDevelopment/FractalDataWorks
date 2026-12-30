using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Results;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces;

/// <summary>The rules for what a workspace, or the template it is made from, may hold and which roles it may state.</summary>
public static class WorkspaceContentRules
{
    /// <summary>The lowest rank a stated role may have.</summary>
    public const int LowestRank = 1;

    /// <summary>The longest name a role may have: the length of the column a membership states it in.</summary>
    public const int LongestRoleName = 50;

    /// <summary>Gets the highest rank a stated role may have: just below Steward, which decides the roles.</summary>
    public static int HighestRank => WorkspaceMemberRoles.Steward.Rank - 1;

    /// <summary>Checks one item type a workspace or a template is to hold.</summary>
    /// <param name="owner">The name of the workspace or template.</param>
    /// <param name="itemType">The item type's name.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>The item type; or the refusal of a name this host has no item type of, or of a type that is part of another.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Result<IWorkspaceItemType> ItemType(string owner, string itemType, ILogger logger)
    {
        var found = Known(itemType);
        if (found is null)
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceItemTypeUnknown"), logger,
                ResultDetails.Create("name", owner, "value", itemType, "kinds", Names()));
        }

        return found.Listing.PartOf is { } whole
            ? Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceItemTypeStatedWrongly"), logger,
                ResultDetails.Create("name", owner, "itemType", itemType, "reason", $"it is part of {whole}, which is stated instead"))
            : Result<IWorkspaceItemType>.Succeeded(found);
    }

    /// <summary>Checks a role a workspace or a template is to state.</summary>
    /// <param name="owner">The name of the workspace or template.</param>
    /// <param name="role">The role.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>Success, or the refusal with its reason.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Result Role(string owner, StatedRole role, ILogger logger)
    {
        var reason = Reason(role);
        return reason is null
            ? Result.Succeeded()
            : Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceRoleInvalid"), logger,
                ResultDetails.Create("name", owner, "role", role.Name, "reason", reason));
    }

    private static string? Reason(StatedRole role)
    {
        if (string.IsNullOrWhiteSpace(role.Name) || role.Name.Length > LongestRoleName)
            return $"a role has a name of at most {LongestRoleName} characters";
        if (WorkspaceMemberRoles.All().Any(known => string.Equals(known.Name, role.Name, StringComparison.OrdinalIgnoreCase)))
            return "every workspace has a role of that name";
        if (role.Rank < LowestRank || role.Rank > HighestRank)
            return $"its rank must be from {LowestRank} to {HighestRank}";

        var wrong = role.Rights.FirstOrDefault(right => !MayState(right.ItemType));
        if (wrong is not null)
            return $"'{wrong.ItemType}' is not an item type a right can state; the item types are {WorkspaceRoleRights.AnyItemType}, {Names()}";

        var twice = role.Rights.GroupBy(right => right.ItemType, StringComparer.Ordinal).FirstOrDefault(group => group.Count() > 1);
        return twice is null ? null : $"it states its rights on {twice.Key} more than once";
    }

    /// <summary>Tells whether this host has an item type of the name that a workspace may hold.</summary>
    /// <param name="itemType">The item type's name.</param>
    /// <returns>True when it has one, and the type is not part of another.</returns>
    public static bool MayHold(string itemType) => Known(itemType) is { Listing.PartOf: null };

    private static bool MayState(string itemType)
        => string.Equals(itemType, WorkspaceRoleRights.AnyItemType, StringComparison.Ordinal) || MayHold(itemType);

    private static IWorkspaceItemType? Known(string itemType)
        => string.IsNullOrWhiteSpace(itemType) || WorkspaceItemTypes.ByName(itemType) is var found && ReferenceEquals(found, WorkspaceItemTypes.NotFound) ? null : found;

    private static string Names()
        => string.Join(", ", WorkspaceItemTypes.All().Where(known => known.Listing.PartOf is null).Select(known => known.Name).OrderBy(name => name, StringComparer.Ordinal));
}
