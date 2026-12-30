using System.Linq;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Data.Endpoints.Tests.Bindings;
using Fdw.Services.Workspaces.Endpoints;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>A workspace is answered with the names of its owner and members, and with what the caller may change in it (FDW-10585).</summary>
[Trait("Priority", "P0")]
[Trait("Category", "Workspaces")]
public sealed class WorkspaceReadRouteTests
{
    private readonly OwnedWorkspaceWorld _world = new();

    private Task<Result<WorkspaceDetailResponse?>> Read(OwnedWorkspaceCaller caller)
        => _world.RoutesAs(caller).Reading().Read(new WorkspaceNameRequest { Name = "VendorTeam" }, TestContext.Current.CancellationToken);

    [Fact]
    public async Task ACallerWithNoPermissionGetsTheNamesInOneReadOfTheUsers()
    {
        var read = await Read(OwnedWorkspaceCaller.Member);

        var detail = read.ShouldHaveSucceeded().ShouldNotBeNull();
        detail.OwnerName.ShouldBe("owner");
        detail.Members.Select(member => (member.SubjectType, member.MemberRole, member.Name)).ShouldBe(
            [("User", "Consumer", "consumer"), ("Role", "Consumer", "Analysts"), ("User", "Steward", null)]);
        _world.UserReads.ShouldHaveSingleItem().Count.ShouldBe(3);
    }

    [Fact]
    public async Task AStewardIsToldWhatTheyMayChange()
    {
        var detail = (await Read(OwnedWorkspaceCaller.Member)).ShouldHaveSucceeded().ShouldNotBeNull();

        (detail.MayChangeWorkspace, detail.MayManageMembers, detail.MayManageRoles).ShouldBe((true, true, true));
    }

    [Fact]
    public async Task UsersThatCannotBeReadFailTheRead()
    {
        _world.UsersUnreadable = true;

        (await Read(OwnedWorkspaceCaller.Member)).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task AChangeByACallerWhoMayNotViewTheWorkspaceTellsNoRights()
    {
        var changed = await _world.RoutesAs(OwnedWorkspaceCaller.TenantAdministrator).Updating()
            .Change(new UpdateWorkspaceRequest { Name = "VendorTeam", DisplayName = "Vendors" }, TestContext.Current.CancellationToken);

        var detail = changed.ShouldHaveSucceeded();
        detail.OwnerName.ShouldBe("owner");
        (detail.MayChangeWorkspace, detail.MayManageMembers, detail.MayManageRoles).ShouldBe((null, null, null));
    }
}
