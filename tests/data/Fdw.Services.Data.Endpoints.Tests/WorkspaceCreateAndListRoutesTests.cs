using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Data.Endpoints.Tests.Bindings;
using Fdw.Services.Workspaces.Endpoints;
using Microsoft.AspNetCore.Http;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Endpoints.Tests;

/// <summary>A workspace is made from a template, which the request may name, and the workspace list may be asked for the workspaces that can hold one type of item.</summary>
[Trait("Priority", "P0")]
[Trait("Category", "Workspaces")]
public sealed class WorkspaceCreateAndListRoutesTests
{
    private readonly OwnedWorkspaceWorld _world = new();

    private static CreateWorkspaceRequest Quakes(string? template = null) => new()
    {
        Name = "Quakes", Template = template, Status = "Active", Visibility = "Private", JoinPolicy = "Closed",
    };

    private Task<IGenericResult<WorkspaceDetailResponse>> Make(CreateWorkspaceRequest request)
        => _world.RoutesAs(OwnedWorkspaceCaller.StoreReader).Creating().Make(request, TestContext.Current.CancellationToken);

    [Theory]
    [InlineData(null, "DataSet")]
    [InlineData("Records", "Document")]
    public async Task AWorkspaceIsMadeFromTheTemplateNamedOrTheDefaultInTheTenantsDefaultOrganization(string? template, string holds)
    {
        var made = await Make(Quakes(template));

        made.IsSuccess.ShouldBeTrue(made.CurrentMessage);
        _world.Created.ShouldNotBeNull().ItemTypes.ShouldHaveSingleItem().Name.ShouldBe(holds);
        _world.Created.Roles.Select(role => role.Name).ShouldBe(["Contributor", "Consumer", "Observer"]);
        _world.Created.OrganizationId.ToString().ShouldEndWith("c1", customMessage: "the organization the tenant has; making a workspace makes none");
        made.Value!.Roles.Select(role => role.Name).ShouldBe(["Owner", "Steward", "Contributor", "Consumer", "Observer"]);
    }

    [Fact]
    public void AClientThatStillNamesATypeOfWorkspaceIsToldTheField()
        => Should.Throw<JsonException>(() => JsonSerializer.Deserialize<CreateWorkspaceRequest>(
            """{ "name": "Quakes", "implementation": "DataDevelopmentWorkspace" }""", JsonSerializerOptions.Web)).Message.ShouldContain("'implementation'");

    [Fact]
    public async Task ASettingTheRequestStatesReplacesTheTemplates()
    {
        var request = Quakes();
        (request.HoldsDevelopmentWork, request.AcceptsPromotions) = (true, false);

        (await Make(request)).IsSuccess.ShouldBeTrue();

        _world.Created.ShouldNotBeNull().HoldsDevelopmentWork.ShouldBeTrue();
        _world.Created.AcceptsPromotions.ShouldBeFalse();
    }

    [Theory]
    [InlineData("NoSuchTemplate")]
    [InlineData("Platform")]
    public async Task ATemplateThatIsNotThereOrNotOfferedMakesNothing(string template)
    {
        var made = await Make(Quakes(template));

        made.Code!.Name.ShouldBe("WorkspaceTemplateUnknown");
        _world.Created.ShouldBeNull();
    }

    [Fact]
    public async Task TheRoleWhoeverAsksIsGivenIsOneOfTheTemplates()
    {
        var request = Quakes();
        (request.JoinPolicy, request.AutoApproveRole) = ("AutoApprove", "Reader");

        (await Make(request)).Code!.Name.ShouldBe("WorkspaceAutoApproveRoleInvalid");

        request.AutoApproveRole = "Consumer";
        (await Make(request)).IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [InlineData("", 1)]
    [InlineData("?itemType=DataSet", 1)]
    [InlineData("?itemType=TestNobodyHolds", -1)]
    public async Task TheListMayBeLimitedToTheWorkspacesThatHoldAnItemType(string query, int count)
    {
        var listed = await _world.RoutesAs(OwnedWorkspaceCaller.Member, http => http.Request.QueryString = new QueryString(query)).Listing()
            .Names(TestContext.Current.CancellationToken);

        listed.IsSuccess.ShouldBe(count >= 0, listed.CurrentMessage);
        if (count >= 0) listed.Value!.Count.ShouldBe(count);
        else listed.Code!.Name.ShouldBe("WorkspaceItemTypeUnknown");
    }
}
