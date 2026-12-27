using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Fdw.Services.Data.Endpoints.Tests.Bindings;
using Fdw.Services.Workspaces.Endpoints;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>The names in requests to join a workspace (FDW-10655).</summary>
[Trait("Priority", "P0")]
[Trait("Category", "Workspaces")]
public sealed class WorkspaceMembershipRequestNameTests
{
    private const string Name = "VendorTeam";

    private readonly OwnedWorkspaceWorld _world = new();

    // Runs a route as a member with no platform permission, and reads what it sent.
    private async Task<WorkspaceMembershipRequestDto> Sent(Func<OwnedWorkspaceRoutes, Task> route)
    {
        using var body = new MemoryStream();
        await route(_world.RoutesAs(OwnedWorkspaceCaller.Member, http => http.Response.Body = body));
        return JsonSerializer.Deserialize<WorkspaceMembershipRequestDto>(body.ToArray(), JsonSerializerOptions.Web)!;
    }

    private static Task Approve(OwnedWorkspaceRoutes routes) => routes.Approving().HandleAsync(
        new ApproveWorkspaceMembershipRequestRequest { Name = Name, RequestId = OwnedWorkspaceWorld.RequestId, GrantedRole = "Contributor" },
        TestContext.Current.CancellationToken);

    private static Task Deny(OwnedWorkspaceRoutes routes) => routes.Denying().HandleAsync(
        new DenyWorkspaceMembershipRequestRequest { Name = Name, RequestId = OwnedWorkspaceWorld.RequestId }, TestContext.Current.CancellationToken);

    [Fact]
    public async Task ACallerWithNoPermissionGetsTheNamesInOneReadOfTheUsers()
    {
        var read = await _world.RoutesAs(OwnedWorkspaceCaller.Member).ListingRequests()
            .Requests(new WorkspaceNameRequest { Name = Name }, TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        // The subject of the first request and the reviewer of the last have no account; nobody has reviewed the first.
        read.Value!.Select(request => (request.SubjectType, request.RequestedByName, request.SubjectName, request.ReviewedByName)).ShouldBe(
            [("User", "consumer", null, null), ("Role", "consumer", "Analysts", "owner"), ("User", "consumer", "consumer", null)]);
        _world.UserReads.ShouldHaveSingleItem().Count.ShouldBe(4);
    }

    [Fact]
    public async Task UsersThatCannotBeReadFailTheList()
    {
        _world.UsersUnreadable = true;

        (await _world.RoutesAs(OwnedWorkspaceCaller.Member).ListingRequests()
            .Requests(new WorkspaceNameRequest { Name = Name }, TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
    }

    [Theory]
    [InlineData(true, "Approved")]
    [InlineData(false, "Declined")]
    public async Task AReviewAnswersTheNamesAndAsksForTheReviewers(bool approves, string status)
    {
        var sent = await Sent(approves ? Approve : Deny);

        (sent.Status, sent.RequestedByName, sent.SubjectName).ShouldBe((status, "consumer", null));
        _world.UserReads.ShouldHaveSingleItem().ShouldContain(sent.ReviewedByUserId!.Value);
        _world.Changes.ShouldBe(["save"]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UsersThatCannotBeReadLeaveTheRequestUnreviewed(bool approves)
    {
        _world.UsersUnreadable = true;

        var routes = _world.RoutesAs(OwnedWorkspaceCaller.Member);
        await (approves ? Approve(routes) : Deny(routes));

        _world.UserReads.ShouldHaveSingleItem();
        _world.Changes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARequestIsSavedOnlyWhenItsNamesCanBeRead(bool unreadable)
    {
        _world.JoinPolicy = "RequestToJoin";
        _world.UsersUnreadable = unreadable;

        var asked = await _world.RoutesAs(OwnedWorkspaceCaller.Member).Asking()
            .Ask(new RequestWorkspaceMembershipRequest { Name = Name, RequestedRole = "Consumer" }, TestContext.Current.CancellationToken);

        asked.IsFailure.ShouldBe(unreadable);
        _world.UserReads.ShouldHaveSingleItem().Count.ShouldBe(1);
        _world.Changes.Count.ShouldBe(unreadable ? 0 : 1);
    }
}
