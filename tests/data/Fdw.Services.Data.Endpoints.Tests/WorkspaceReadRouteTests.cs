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

    private Task<IGenericResult<WorkspaceDetailResponse?>> Read(OwnedWorkspaceCaller caller)
        => _world.RoutesAs(caller).Reading().Read(new WorkspaceNameRequest { Name = "VendorTeam" }, TestContext.Current.CancellationToken);

    [Fact]
    public async Task ACallerWithNoPermissionGetsTheNamesInOneReadOfTheUsers()
    {
        var read = await Read(OwnedWorkspaceCaller.Member);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.Value!.OwnerName.ShouldBe("owner");
        read.Value.Members.Select(member => (member.SubjectType, member.MemberRole, member.Name)).ShouldBe(
            [("User", "Consumer", "consumer"), ("Role", "Consumer", "Analysts"), ("User", "Steward", null)]);
        _world.UserReads.ShouldHaveSingleItem().Count.ShouldBe(3);
    }

    [Fact]
    public async Task AStewardIsToldWhatTheyMayChange()
    {
        var detail = (await Read(OwnedWorkspaceCaller.Member)).Value!;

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

        changed.IsSuccess.ShouldBeTrue(changed.CurrentMessage);
        changed.Value!.OwnerName.ShouldBe("owner");
        (changed.Value.MayChangeWorkspace, changed.Value.MayManageMembers, changed.Value.MayManageRoles).ShouldBe((null, null, null));
    }
}
