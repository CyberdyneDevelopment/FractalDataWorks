using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Workspaces;
using Fdw.Tests.Workspaces;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>One person's own workspace: its owner is given the items in it, and nobody is shown the workspace.</summary>
[Collection(nameof(ServicesTestCollection))]
[Trait("Priority", "P0")]
[Trait("Category", "Workspaces")]
public sealed class PersonalWorkspaceTests
{
    private static WorkspaceConfiguration Personal(bool isOwn, string? role = null, string visibility = "Private")
    {
        var workspace = CallerInWorkspace.Workspace(role, visibility);
        workspace.IsPersonal = true;
        if (isOwn) workspace.OwnerUserId = CallerInWorkspace.Id;
        return workspace;
    }

    private static async Task<List<Result>> AboutTheWorkspace(WorkspaceAccessPolicy policy, WorkspaceConfiguration workspace)
    {
        var ct = TestContext.Current.CancellationToken;
        return
        [
            await policy.MaySee(workspace, ct), await policy.MayView(workspace, ct), await policy.MayWrite(workspace, ct), await policy.MayManageMembers(workspace, ct),
            await policy.MayManageRoles(workspace, ct), await policy.MayManageRole(workspace, WorkspaceRoles.ByName(workspace, "Consumer"), ct), (await policy.ItemAccess(workspace, ct)).WithoutValue(),
        ];
    }

    private static async Task<List<Result>> AboutTheItems(WorkspaceAccessPolicy policy, WorkspaceConfiguration workspace)
    {
        var ct = TestContext.Current.CancellationToken;
        return
        [
            await policy.MayViewItems(workspace, "Document", ct), await policy.MayReadItems(workspace, "Document", ct),
            await policy.MayAddItems(workspace, "Document", ct), await policy.MayManageItems(workspace, "Document", ct), (await policy.ItemRights(workspace, "Document", ct)).WithoutValue(),
        ];
    }

    // The refusal a workspace that is not there gives, so nothing says that it exists.
    private static bool Hidden(Result answer) => answer.Code!.Name == "WorkspaceNotVisible";

    [Fact]
    public async Task ItsOwnerIsGivenTheItemsAndNotTheWorkspace()
    {
        var workspace = Personal(isOwn: true);

        (await AboutTheItems(CallerInWorkspace.Policy(), workspace)).ShouldAllBe(answer => answer.IsSuccess);
        (await AboutTheWorkspace(CallerInWorkspace.Policy(), workspace)).ShouldAllBe(answer => answer.IsFailure && Hidden(answer));
    }

    [Theory]
    [InlineData("the platform's administrator", null, "Private", new[] { "*:*", "workspaces:*", "workspaces:read", "workspaces:query", "workspaces:write", "workspaces:members" })]
    [InlineData("a member, should a row say so", "Steward", "Private", new string[0])]
    [InlineData("anyone, should it say it is open", null, "Open", new string[0])]
    public async Task NobodyElseIsGivenAnything(string who, string? role, string visibility, string[] permissions)
    {
        var workspace = Personal(isOwn: false, role, visibility);
        var policy = CallerInWorkspace.Policy([.. permissions, WorkspacePermissionNames.For(workspace.Id, "*")]);

        var answers = (await AboutTheWorkspace(policy, workspace)).Concat(await AboutTheItems(policy, workspace));

        answers.ShouldAllBe(answer => answer.IsFailure && Hidden(answer), who);
    }

    [Fact]
    public async Task ADataStoreItHoldsIsManagedByItsOwnerOnly()
    {
        var policy = CallerInWorkspace.Policy("workspaces:write");
        var (own, anothers) = (Personal(isOwn: true), Personal(isOwn: false, "Steward"));

        var standings = (await policy.ManageStandings([own, anothers], "DataStore", TestContext.Current.CancellationToken)).ShouldHaveSucceeded();

        standings[own.Id].ShouldBe(new WorkspaceItemStanding(true, true));
        standings[anothers.Id].ShouldBe(new WorkspaceItemStanding(false, false));
    }
}
