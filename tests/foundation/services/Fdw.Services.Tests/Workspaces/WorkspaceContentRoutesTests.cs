using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Endpoints;
using Fdw.Services.Workspaces.Results;
using Fdw.Tests.Workspaces;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>The routes that change a workspace's roles and item types and a tenant's templates: what they pass on and what they answer.</summary>
[Collection(nameof(ServicesTestCollection))]
[Trait("Priority", "P0")]
[Trait("Category", "Workspaces")]
public sealed class WorkspaceContentRoutesTests
{
    private static readonly Guid Tenant = Guid.NewGuid();

    private sealed class SaveRole(IWorkspaceContents contents) : SaveWorkspaceRoleEndpointBase(contents);

    private sealed class RemoveItemType(IWorkspaceContents contents) : DeleteWorkspaceItemTypeEndpointBase(contents);

    private sealed class SaveTemplate(IWorkspaceTemplates templates, IAuthenticationContextAccessor caller) : SaveWorkspaceTemplateEndpointBase(templates, caller);

    private static IAuthenticationContextAccessor ActingIn(Guid? tenant)
    {
        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.ActiveTenantId).Returns(tenant);
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupGet(a => a.Current).Returns(caller.Object);
        return accessor.Object;
    }

    private static IGenericResult<IWorkspaceImplementationConfiguration> Refused(string code)
        => GenericResult<IWorkspaceImplementationConfiguration>.Failure(
            WorkspacesResultCodes.ByName(code), NullLogger.Instance, ResultDetails.Create("name", "Quakes", "role", "Writer", "reason", "a member holds it"));

    [Fact]
    public async Task ASavedRoleIsAnsweredWithItsRights()
    {
        var workspace = CallerInWorkspace.Workspace("Steward");
        var contents = new Mock<IWorkspaceContents>(MockBehavior.Strict);
        contents.Setup(c => c.SaveRole("Quakes", It.Is<StatedRole>(r => r.Name == "Observer" && r.Rank == 10 && r.Rights.Count == 1 && r.Rights[0].Rights.MayView), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IWorkspaceImplementationConfiguration>.Success(workspace));
        var endpoint = Factory.Create<SaveRole>(contents.Object);

        await endpoint.HandleAsync(
            new SaveWorkspaceRoleRequest { Name = "Quakes", Role = "Observer", Rank = 10, Rights = [new WorkspaceRoleRightDto { ItemType = "Any", MayView = true }] }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(200);
        endpoint.Response.Name.ShouldBe("Observer");
        endpoint.Response.Rights.ShouldHaveSingleItem().MayView.ShouldBeTrue();
    }

    [Theory]
    [InlineData("WorkspaceRoleInvalid", 400)]
    [InlineData("WorkspaceRolesNotManageable", 403)]
    public async Task ARefusedRoleIsAnsweredWithTheStatusOfItsCode(string code, int status)
    {
        var contents = new Mock<IWorkspaceContents>();
        contents.Setup(c => c.SaveRole(It.IsAny<string>(), It.IsAny<StatedRole>(), It.IsAny<CancellationToken>())).ReturnsAsync(Refused(code));
        var endpoint = Factory.Create<SaveRole>(contents.Object);

        await endpoint.HandleAsync(new SaveWorkspaceRoleRequest { Name = "Quakes", Role = "Writer", Rank = 5 }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(status);
    }

    [Fact]
    public async Task AnItemTypeInUseIsAnsweredAsAConflict()
    {
        var contents = new Mock<IWorkspaceContents>();
        contents.Setup(c => c.RemoveItemType("Quakes", "DataSet", It.IsAny<CancellationToken>())).ReturnsAsync(Refused("WorkspaceItemTypeInUse"));
        var endpoint = Factory.Create<RemoveItemType>(contents.Object);

        await endpoint.HandleAsync(new WorkspaceItemTypeRequest { Name = "Quakes", ItemType = "DataSet" }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(409);
    }

    [Fact]
    public async Task ATemplateIsSavedInTheTenantTheCallerActsIn()
    {
        var templates = new WorkspaceTemplates(WorkspaceTemplateDoubles.Reading(), WorkspaceTemplateDoubles.Limit(null));
        var endpoint = Factory.Create<SaveTemplate>(templates, ActingIn(Tenant));

        await endpoint.HandleAsync(new SaveWorkspaceTemplateRequest { Name = "Chat", SingularName = "Chat room", PluralName = "Chat rooms", IsOffered = true, ItemTypes = ["Document"] }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(200);
        endpoint.Response.ShouldSatisfyAllConditions(
            made => made.Name.ShouldBe("Chat"), made => made.IsOwn.ShouldBeTrue(), made => made.ItemTypes.ShouldBe(["Document"]), made => made.PluralName.ShouldBe("Chat rooms"));
    }

    [Fact]
    public async Task ACallerWhoActsInNoTenantSavesNoTemplate()
    {
        var templates = new Mock<IWorkspaceTemplates>(MockBehavior.Strict);
        var endpoint = Factory.Create<SaveTemplate>(templates.Object, ActingIn(null));

        await endpoint.HandleAsync(new SaveWorkspaceTemplateRequest { Name = "Chat" }, CancellationToken.None);

        endpoint.HttpContext.Response.StatusCode.ShouldBe(400);
    }
}
