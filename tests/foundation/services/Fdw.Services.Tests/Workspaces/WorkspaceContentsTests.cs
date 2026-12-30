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

/// <summary>Who may change the roles and item types of a workspace, what a change may state, and what is refused while it is in use.</summary>
[Collection(nameof(ServicesTestCollection))]
[Trait("Priority", "P0")]
[Trait("Category", "Workspaces")]
public sealed class WorkspaceContentsTests
{
    private sealed class Rig
    {
        public Rig(WorkspaceConfiguration workspace, bool gateAdmits = true, bool holdsAny = false, string? limit = null, params string[] permissions)
        {
            Workspaces.Setup(w => w.Get("Quakes", It.IsAny<CancellationToken>())).ReturnsAsync(Result<IWorkspaceImplementationConfiguration>.Succeeded(workspace));
            Workspaces.Setup(w => w.Update<IWorkspaceImplementationConfiguration>(workspace, It.IsAny<string>(), It.IsAny<string>(), "Quakes", It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
            Gate.Setup(g => g.Admit(workspace, It.IsAny<WorkspaceStandingGrant>(), It.IsAny<Func<CancellationToken, Task<Result>>>(), It.IsAny<CancellationToken>()))
                .Returns((IWorkspaceImplementationConfiguration _, WorkspaceStandingGrant _, Func<CancellationToken, Task<Result>> change, CancellationToken token) =>
                    gateAdmits ? change(token) : Task.FromResult<Result>(Failure.From(WorkspacesResultCodes.ByName("WorkspaceAccessUndetermined"), NullLogger.Instance, ResultDetails.Create("name", "Quakes"))));
            Retirement.Setup(r => r.RemoveRole(workspace, It.IsAny<WorkspaceRoleConfiguration>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
            Retirement.Setup(r => r.RemoveItemType(workspace, It.IsAny<WorkspaceItemTypeConfiguration>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result.Succeeded());
            Retirement.Setup(r => r.RemoveRoleRight(workspace, It.IsAny<WorkspaceRoleRightConfiguration>(), It.IsAny<CancellationToken>()))
                .Callback((IWorkspaceImplementationConfiguration _, WorkspaceRoleRightConfiguration right, CancellationToken _) => workspace.RoleRights.Remove(right))
                .ReturnsAsync(Result.Succeeded());
            Items.Setup(i => i.HoldsAny(workspace, It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(Result<bool>.Succeeded(holdsAny));
            Service = new WorkspaceContents(
                Workspaces.Object, CallerInWorkspace.Policy(permissions), Gate.Object, Retirement.Object, Items.Object, WorkspaceTemplateDoubles.Limit(limit));
        }

        public Mock<IWorkspaceConfigurationProvider> Workspaces { get; } = new(MockBehavior.Strict);

        public Mock<IWorkspaceOwnedItemGate> Gate { get; } = new(MockBehavior.Strict);

        public Mock<IWorkspaceChildRetirement> Retirement { get; } = new(MockBehavior.Strict);

        public Mock<IWorkspaceItems> Items { get; } = new(MockBehavior.Strict);

        public WorkspaceContents Service { get; }

        public int Saves => Workspaces.Invocations.Count(call => string.Equals(call.Method.Name, "Update", StringComparison.Ordinal));
    }

    private static StatedRole Role(string name, int rank = 20, bool manages = false, params StatedRoleRight[] rights) => new(name, rank, MayChangeWorkspace: false, manages, rights);

    private static StatedRoleRight Right(string itemType, WorkspaceItemRights rights) => new(itemType, rights);

    private static readonly WorkspaceItemRights Reads = new(true, true, false, false);

    [Fact]
    public async Task AStewardAddsARoleAndItsRightsAreInForce()
    {
        var workspace = CallerInWorkspace.Workspace("Steward");
        var rig = new Rig(workspace);

        var saved = await rig.Service.SaveRole("Quakes", Role("Writer", 25, false, Right("Document", WorkspaceItemRights.All)), TestContext.Current.CancellationToken);

        saved.IsSuccess.ShouldBeTrue(saved.CurrentMessage);
        rig.Saves.ShouldBe(1);
        WorkspaceRoles.ByName(workspace, "Writer").RightsOn(WorkspaceItemTypes.ByName("Document")).ShouldBe(WorkspaceItemRights.All);
        WorkspaceRoles.ByName(workspace, "Writer").RightsOn(WorkspaceItemTypes.ByName("DataSet")).ShouldBe(WorkspaceItemRights.None);
        rig.Gate.Invocations.ShouldBeEmpty("nobody holds a role that is new");
    }

    [Theory]
    [InlineData("Contributor", "WorkspaceRolesNotManageable")]
    [InlineData(null, "WorkspaceNotVisible")]
    public async Task NobodyElseChangesRolesOrItemTypes(string? role, string code)
    {
        var rig = new Rig(CallerInWorkspace.Workspace(role));
        var ct = TestContext.Current.CancellationToken;

        (await rig.Service.SaveRole("Quakes", Role("Writer"), ct)).Code!.Name.ShouldBe(code);
        (await rig.Service.RemoveRole("Quakes", "Observer", ct)).Code!.Name.ShouldBe(code);
        (await rig.Service.AllowItemType("Quakes", "Document", ct)).Code!.Name.ShouldBe(code);
        (await rig.Service.RemoveItemType("Quakes", "DataSet", ct)).Code!.Name.ShouldBe(code);
        rig.Saves.ShouldBe(0);
        rig.Retirement.Invocations.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Owner", 20, "DataSet")]
    [InlineData("steward", 20, "DataSet")]
    [InlineData("", 20, "DataSet")]
    [InlineData("Writer", 0, "DataSet")]
    [InlineData("Writer", 40, "DataSet")]
    [InlineData("Writer", 20, "Spreadsheet")]
    [InlineData("Writer", 20, "DataPath")]
    [InlineData("observer", 10, "DataSet")]
    public async Task ARoleAWorkspaceCannotHaveIsRefused(string name, int rank, string itemType)
    {
        var rig = new Rig(CallerInWorkspace.Workspace("Steward"));

        var saved = await rig.Service.SaveRole("Quakes", Role(name, rank, false, Right(itemType, Reads)), TestContext.Current.CancellationToken);

        saved.Code.ShouldBeOfType<WorkspaceRoleInvalidCode>();
        rig.Saves.ShouldBe(0);
    }

    [Fact]
    public async Task AChangeThatGivesARolesHoldersMorePassesTheGateAndARefusalChangesNothing()
    {
        var workspace = CallerInWorkspace.Workspace("Steward");
        var rig = new Rig(workspace, gateAdmits: false);

        var saved = await rig.Service.SaveRole(
            "Quakes", Role("Observer", 10, false, Right(WorkspaceRoleRights.AnyItemType, Reads)), TestContext.Current.CancellationToken);

        saved.IsFailure.ShouldBeTrue();
        rig.Saves.ShouldBe(0);
        WorkspaceRoles.ByName(workspace, "Observer").RightsOn(WorkspaceItemTypes.ByName("DataSet")).MayRead.ShouldBeFalse();
    }

    [Fact]
    public async Task ARightThatIsNoLongerStatedIsRetiredAndOneThatStaysKeepsItsRow()
    {
        var workspace = CallerInWorkspace.Workspace("Steward");
        workspace.RoleRights.Add(DataWorkspaceContents.Right("Consumer", "DataSet", Reads));
        var kept = WorkspaceRoles.RightsOf(workspace, "Consumer").Single(right => right.ItemType == WorkspaceRoleRights.AnyItemType).Id;
        var rig = new Rig(workspace);

        var saved = await rig.Service.SaveRole(
            "Quakes", Role("Consumer", 20, false, Right(WorkspaceRoleRights.AnyItemType, new WorkspaceItemRights(true, false, false, false))), TestContext.Current.CancellationToken);

        saved.IsSuccess.ShouldBeTrue(saved.CurrentMessage);
        WorkspaceRoles.RightsOf(workspace, "Consumer").ShouldHaveSingleItem().Id.ShouldBe(kept);
        rig.Retirement.Verify(r => r.RemoveRoleRight(workspace, It.Is<WorkspaceRoleRightConfiguration>(right => right.ItemType == "DataSet"), It.IsAny<CancellationToken>()), Times.Once);
        rig.Gate.Invocations.ShouldBeEmpty("the role does less");
    }

    [Fact]
    public async Task ARoleInUseIsNotRemovedAndAFreeOneIs()
    {
        var workspace = CallerInWorkspace.Workspace("Steward");
        workspace.Members.Add(CallerInWorkspace.Member(Guid.NewGuid(), "Consumer"));
        workspace.AutoApproveRole = "Observer";
        var rig = new Rig(workspace);
        var ct = TestContext.Current.CancellationToken;

        (await rig.Service.RemoveRole("Quakes", "Consumer", ct)).Code.ShouldBeOfType<WorkspaceRoleInUseCode>();
        (await rig.Service.RemoveRole("Quakes", "Observer", ct)).Code.ShouldBeOfType<WorkspaceRoleInUseCode>();
        (await rig.Service.RemoveRole("Quakes", "Steward", ct)).Code.ShouldBeOfType<WorkspaceChildNotFoundCode>();
        (await rig.Service.RemoveRole("Quakes", "Contributor", ct)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task TheRoleWhoeverJoinsIsGivenCannotStartToManageMembers()
    {
        var workspace = CallerInWorkspace.Workspace("Steward");
        workspace.AutoApproveRole = "Observer";

        var saved = await new Rig(workspace).Service.SaveRole("Quakes", Role("Observer", 10, manages: true), TestContext.Current.CancellationToken);

        saved.Code.ShouldBeOfType<WorkspaceRoleInvalidCode>();
    }

    [Fact]
    public async Task AnItemTypeIsAllowedOnceWithinTheTenantsLimit()
    {
        var workspace = CallerInWorkspace.Workspace("Steward");
        workspace.ItemTypes = [];
        var ct = TestContext.Current.CancellationToken;
        var rig = new Rig(workspace, limit: "DataSet");

        (await rig.Service.AllowItemType("Quakes", "Pipeline", ct)).IsFailure.ShouldBeTrue();
        (await rig.Service.AllowItemType("Quakes", "Document", ct)).Code.ShouldBeOfType<WorkspaceItemTypeOutsideTenantLimitCode>();
        (await rig.Service.AllowItemType("Quakes", "DataSet", ct)).IsSuccess.ShouldBeTrue();
        (await rig.Service.AllowItemType("Quakes", "DataSet", ct)).IsSuccess.ShouldBeTrue();

        workspace.ItemTypes.ShouldHaveSingleItem().Name.ShouldBe("DataSet");
        rig.Saves.ShouldBe(1);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnItemTypeStaysWhileTheWorkspaceHoldsAnItemOfIt(bool holdsAny)
    {
        var workspace = CallerInWorkspace.Workspace("Steward");
        var rig = new Rig(workspace, holdsAny: holdsAny);

        var removed = await rig.Service.RemoveItemType("Quakes", "DataSet", TestContext.Current.CancellationToken);

        removed.IsSuccess.ShouldBe(!holdsAny, removed.CurrentMessage);
        if (holdsAny) removed.Code.ShouldBeOfType<WorkspaceItemTypeInUseCode>();
    }

    // FDW-10710: whether an item of it is left cannot be asked for a type this host does not have, so it is not asked.
    [Fact]
    public async Task AnItemTypeThisHostNoLongerHasIsTakenOff()
    {
        var workspace = CallerInWorkspace.Workspace("Steward");
        workspace.ItemTypes = [new WorkspaceItemTypeConfiguration { Id = Guid.CreateVersion7(), Name = "Spreadsheet" }];
        var rig = new Rig(workspace, holdsAny: true);

        var removed = await rig.Service.RemoveItemType("Quakes", "Spreadsheet", TestContext.Current.CancellationToken);

        removed.IsSuccess.ShouldBeTrue(removed.CurrentMessage);
        rig.Items.Invocations.ShouldBeEmpty();
    }
}
