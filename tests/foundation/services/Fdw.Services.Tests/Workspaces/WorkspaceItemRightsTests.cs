using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Authorization;
using Fdw.Services.Authorization.Configuration;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Results;
using Fdw.Tests.Workspaces;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>What a role may do is stated for each item type, and nothing is allowed that no role says; an item type for members only is reached by nobody else.</summary>
[Collection(nameof(ServicesTestCollection))]
[Trait("Priority", "P0")]
[Trait("Category", "Workspaces")]
public sealed class WorkspaceItemRightsTests
{
    private const string Private = TestMembersOnlyWorkspaceItemType.TypeName;

    private static async Task<string> May(WorkspaceAccessPolicy policy, WorkspaceConfiguration workspace, string itemType)
    {
        var ct = TestContext.Current.CancellationToken;
        var asked = new List<(string Right, IGenericResult Answer)>
        {
            ("view", await policy.MayViewItems(workspace, itemType, ct)),
            ("read", await policy.MayReadItems(workspace, itemType, ct)),
            ("add", await policy.MayAddItems(workspace, itemType, ct)),
            ("manage", await policy.MayManageItems(workspace, itemType, ct)),
        };
        return string.Join(" ", asked.Where(one => one.Answer.IsSuccess).Select(one => one.Right));
    }

    [Theory]
    [InlineData("Owner", "view read add manage")]
    [InlineData("Steward", "view read add manage")]
    [InlineData("Contributor", "view read add manage")]
    [InlineData("Consumer", "view read")]
    [InlineData("Observer", "view")]
    [InlineData("Auditor", "")]
    public async Task EachRoleOfADataWorkspaceMayDoWhatItCouldBefore(string role, string expected)
        => (await May(CallerInWorkspace.Policy(), CallerInWorkspace.Workspace(role), "DataSet")).ShouldBe(expected);

    [Fact]
    public async Task ARoleGivenOneTypeMayDoNothingWithAnother()
    {
        var workspace = CallerInWorkspace.Workspace("Writer");
        workspace.Roles.Add(new WorkspaceRoleConfiguration { Id = Guid.NewGuid(), Name = "Writer", Rank = 15 });
        workspace.RoleRights.Add(DataWorkspaceContents.Right("Writer", "Document", WorkspaceItemRights.All));

        (await May(CallerInWorkspace.Policy(), workspace, "Document")).ShouldBe("view read add manage");
        (await May(CallerInWorkspace.Policy(), workspace, "DataSet")).ShouldBeEmpty();
        (await CallerInWorkspace.Policy().MayWrite(workspace, TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task ARightOnOneTypeReplacesTheRightOnEveryType()
    {
        var workspace = CallerInWorkspace.Workspace("Consumer");
        workspace.RoleRights.Add(DataWorkspaceContents.Right("Consumer", "DataStore", new WorkspaceItemRights(true, false, false, false)));

        (await May(CallerInWorkspace.Policy(), workspace, "DataStore")).ShouldBe("view");
        (await May(CallerInWorkspace.Policy(), workspace, "DataContainer")).ShouldBe("view", "a container is part of its store");
        (await May(CallerInWorkspace.Policy(), workspace, "DataSet")).ShouldBe("view read");
    }

    [Theory]
    [InlineData("*:*")]
    [InlineData("workspaces:*")]
    [InlineData("workspaces:write")]
    [InlineData("workspaces:query")]
    public async Task NoPermissionReachesAnItemTypeForMembersOnly(string permission)
    {
        var workspace = CallerInWorkspace.Workspace(visibility: "Open");

        (await May(CallerInWorkspace.Policy(permission), workspace, Private)).ShouldBeEmpty();
        (await May(CallerInWorkspace.Policy(permission), workspace, "DataSet")).ShouldNotBeEmpty();
    }

    [Fact]
    public async Task ARoleReachesAnItemTypeForMembersOnlyWhenItNamesTheTypeAndNotThroughAny()
    {
        var workspace = CallerInWorkspace.Workspace("Contributor");
        (await May(CallerInWorkspace.Policy(), workspace, Private)).ShouldBeEmpty();

        workspace.RoleRights.Add(DataWorkspaceContents.Right("Contributor", Private, new WorkspaceItemRights(true, true, false, false)));
        (await May(CallerInWorkspace.Policy(), workspace, Private)).ShouldBe("view read");
        (await May(CallerInWorkspace.Policy(), CallerInWorkspace.Workspace("Steward"), Private)).ShouldBe("view read add manage");
    }

    [Theory]
    [InlineData("Steward", "", true)]
    [InlineData("Contributor", "", false)]
    [InlineData(null, "workspaces:members workspaces:read", true)]
    [InlineData(null, "workspaces:write workspaces:read", false)]
    public async Task OnlyWhoDecidesTheMembersDecidesTheRoles(string? role, string permissions, bool may)
    {
        var policy = CallerInWorkspace.Policy(permissions.Split(' ', StringSplitOptions.RemoveEmptyEntries));

        var asked = await policy.MayManageRoles(CallerInWorkspace.Workspace(role), TestContext.Current.CancellationToken);

        asked.IsSuccess.ShouldBe(may, asked.CurrentMessage);
        if (!may) asked.Code.ShouldBeOfType<WorkspaceRolesNotManageableCode>();
    }
}
