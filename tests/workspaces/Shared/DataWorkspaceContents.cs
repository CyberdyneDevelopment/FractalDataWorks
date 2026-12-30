using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Abstractions;
using Moq;

namespace Fdw.Tests.Workspaces;

/// <summary>What a workspace made from the Data template holds: every registered item type, and the roles Contributor, Consumer and Observer.</summary>
internal static class DataWorkspaceContents
{
    /// <summary>Puts the Data template's item types and roles on a workspace.</summary>
    internal static T WithDataContents<T>(this T workspace)
        where T : IWorkspaceImplementationConfiguration
    {
        (workspace.ItemTypes, workspace.Roles, workspace.RoleRights) = (ItemTypes(), Roles(), RoleRights());
        return workspace;
    }

    /// <summary>Has a mocked workspace answer with the Data template's item types and roles.</summary>
    internal static Mock<IWorkspaceImplementationConfiguration> WithDataContents(this Mock<IWorkspaceImplementationConfiguration> workspace)
    {
        workspace.SetupGet(w => w.ItemTypes).Returns(ItemTypes());
        workspace.SetupGet(w => w.Roles).Returns(Roles());
        workspace.SetupGet(w => w.RoleRights).Returns(RoleRights());
        return workspace;
    }

    internal static IList<WorkspaceItemTypeConfiguration> ItemTypes()
        => [.. WorkspaceItemTypes.All().Where(type => type.Listing.PartOf is null).Select(type => new WorkspaceItemTypeConfiguration { Id = Guid.NewGuid(), Name = type.Name })];

    internal static IList<WorkspaceRoleConfiguration> Roles() =>
    [
        new() { Id = Guid.NewGuid(), Name = "Contributor", Rank = 30, MayChangeWorkspace = true },
        new() { Id = Guid.NewGuid(), Name = "Consumer", Rank = 20 },
        new() { Id = Guid.NewGuid(), Name = "Observer", Rank = 10 },
    ];

    internal static IList<WorkspaceRoleRightConfiguration> RoleRights() =>
    [
        Right("Contributor", WorkspaceRoleRights.AnyItemType, WorkspaceItemRights.All),
        Right("Consumer", WorkspaceRoleRights.AnyItemType, new WorkspaceItemRights(true, true, false, false)),
        Right("Observer", WorkspaceRoleRights.AnyItemType, new WorkspaceItemRights(true, false, false, false)),
    ];

    /// <summary>One right of a role.</summary>
    internal static WorkspaceRoleRightConfiguration Right(string role, string itemType, WorkspaceItemRights rights) => new()
    {
        Id = Guid.NewGuid(),
        Name = string.Concat(role, "/", itemType),
        RoleName = role,
        ItemType = itemType,
        MayView = rights.MayView,
        MayRead = rights.MayRead,
        MayAdd = rights.MayAdd,
        MayManage = rights.MayManage,
    };
}
