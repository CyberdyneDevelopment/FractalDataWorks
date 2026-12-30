using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Results;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces;

/// <summary>Whether a workspace holds items of a type. A part goes where the type it is a part of goes.</summary>
public static class WorkspaceItemAllowance
{
    /// <summary>Tells whether a workspace holds items of a type.</summary>
    /// <param name="workspace">The workspace, with its item types loaded.</param>
    /// <param name="itemType">The item type.</param>
    /// <returns>True when it does.</returns>
    public static bool Holds(IWorkspaceImplementationConfiguration workspace, IWorkspaceItemType itemType)
        => Names(workspace).Contains(WorkspaceItemTypes.Governing(itemType).Name, StringComparer.Ordinal);

    /// <summary>Refuses an item of a type a workspace does not hold.</summary>
    /// <param name="workspace">The workspace, with its item types loaded.</param>
    /// <param name="itemType">The item type.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>Success, or <c>WorkspaceItemTypeNotAllowed</c> naming what the workspace holds.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Result Check(IWorkspaceImplementationConfiguration workspace, IWorkspaceItemType itemType, ILogger logger)
        => Holds(workspace, itemType) ? Result.Succeeded() : Refusal(workspace.Name, itemType, Names(workspace), logger);

    /// <summary>The refusal of an item of a type a workspace does not hold.</summary>
    /// <param name="workspace">The workspace's name.</param>
    /// <param name="itemType">The item type.</param>
    /// <param name="held">The types it holds.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>The refusal.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static Result Refusal(string workspace, IWorkspaceItemType itemType, IEnumerable<string> held, ILogger logger)
        => Failure.From(
            WorkspacesResultCodes.ByName("WorkspaceItemTypeNotAllowed"), logger,
            ResultDetails.Create(
                "name", workspace, "itemType", WorkspaceItemTypes.Governing(itemType).Name,
                "itemTypes", string.Join(", ", held.OrderBy(name => name, StringComparer.Ordinal))));

    private static IEnumerable<string> Names(IWorkspaceImplementationConfiguration workspace)
        => workspace.ItemTypes.Where(held => held.IsCurrent && !held.IsDeleted).Select(held => held.Name);
}
