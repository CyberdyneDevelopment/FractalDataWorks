using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Tests.Workspaces;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Endpoints;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Steps;

/// <summary>
/// The steps of DataStoreOwnership.feature (FDW-8980): placement and re-owning over the recording unit of DefaultWorkspacePlacementTests, the attach endpoint's
/// own refusals, and the owner service's release on archive.
/// </summary>
[Binding]
internal sealed class DataStoreOwnershipSteps
{
    private readonly DefaultWorkspacePlacementTests.Rig _rig = new();
    private IGenericResult? _placed;
    private IGenericResult? _attached;
    private IWorkspaceImplementationConfiguration? _workspace;
    private IReadOnlyList<WorkspaceResourceConfiguration>? _released;

    [When("a {string} is placed")]
    public async Task WhenPlaced(string kind) =>
        _placed = await _rig.Placement().Place(new PlacementRequest(kind, Guid.NewGuid(), "Quakes"), await _rig.Unit(), TestContext.Current.CancellationToken);

    [When("a {string} is re-owned by another workspace")]
    public async Task WhenReowned(string kind) =>
        _placed = await _rig.Placement().Reown(new PlacementRequest(kind, Guid.NewGuid(), "Quakes"), Guid.NewGuid(), await _rig.Unit(), TestContext.Current.CancellationToken);

    [Then("the placement succeeds")]
    public void ThenPlacementSucceeds() => _placed.ShouldNotBeNull().IsSuccess.ShouldBeTrue(_placed.CurrentMessage);

    [Then("one Owns link of the kind {string} is written under the default workspace")]
    public void ThenOneLinkWritten(string kind)
    {
        var row = _rig.Inserts.ShouldHaveSingleItem().ShouldBeAssignableTo<IConfigurationSaveCommand>().InputData.ShouldBeOfType<WorkspaceResourceConfiguration>();
        row.ResourceType.ShouldBe(kind);
        row.Relationship.ShouldBe("Owns");
    }

    [Then("the Owns link is retired and one Owns link of the kind {string} is written")]
    public void ThenRetiredAndWritten(string kind)
    {
        _rig.Inserts.Count.ShouldBe(2);
        _rig.Inserts[0].ShouldBeAssignableTo<IConfigurationRetireCommand>();
        var row = _rig.Inserts[1].ShouldBeAssignableTo<IConfigurationSaveCommand>().InputData.ShouldBeOfType<WorkspaceResourceConfiguration>();
        row.ResourceType.ShouldBe(kind);
        row.Relationship.ShouldBe("Owns");
    }

    [Then("the placement is refused with the code {string}")]
    public void ThenPlacementRefused(string code)
    {
        _placed.ShouldNotBeNull().IsFailure.ShouldBeTrue();
        _placed.Code.ShouldNotBeNull().Name.ShouldBe(code);
    }

    [Then("nothing is written")]
    public void ThenNothingWritten() => _rig.Inserts.ShouldBeEmpty();

    [When("a {string} is attached to a workspace as {string}")]
    public async Task WhenAttached(string kind, string relationship)
    {
        var workspaces = new Mock<IWorkspaceConfigurationProvider>();
        workspaces.Setup(w => w.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IWorkspaceImplementationConfiguration>.Failure(new GenericMessage("the workspace could not be read")));
        _attached = await new Probe(workspaces.Object).Attach("Quakes", kind, relationship);
    }

    [Then("the attach is refused with the code {string}")]
    public void ThenAttachRefused(string code)
    {
        _attached.ShouldNotBeNull().IsFailure.ShouldBeTrue();
        _attached.Code.ShouldNotBeNull().Name.ShouldBe(code);
    }

    [Then("the attach is refused with the workspace read's own failure, past the ownership check")]
    public void ThenAttachReachedTheRead()
    {
        _attached.ShouldNotBeNull().IsFailure.ShouldBeTrue();
        _attached.CurrentMessage.ShouldBe("the workspace could not be read");
    }

    [Given("a workspace that owns a {string} and uses a {string}")]
    public void GivenAWorkspace(string owned, string used)
    {
        var workspace = new Mock<IWorkspaceImplementationConfiguration>();
        workspace.SetupGet(w => w.Name).Returns("Quakes");
        workspace.SetupGet(w => w.Resources).Returns(
        [
            new WorkspaceResourceConfiguration { Id = Guid.NewGuid(), Name = "Owned", ResourceType = owned, ResourceId = Guid.NewGuid(), Relationship = "Owns" },
            new WorkspaceResourceConfiguration { Id = Guid.NewGuid(), Name = "Used", ResourceType = used, ResourceId = Guid.NewGuid(), Relationship = "Uses" },
        ]);
        _workspace = workspace.Object;
    }

    [When("the workspace's owned resources are released on archive")]
    public async Task WhenReleasedOnArchive()
    {
        // Nothing is released, so no row is retired and no unit is written to.
        var owners = new WorkspaceResourceOwners(null!, null!, null!, "PlatformConfiguration", "workspace");
        var released = await owners.ReleaseOnArchive(_workspace.ShouldNotBeNull(), null!, TestContext.Current.CancellationToken);
        released.IsSuccess.ShouldBeTrue(released.CurrentMessage);
        _released = released.Value;
    }

    [Then("no resource is released")]
    public void ThenNoneReleased() => _released.ShouldNotBeNull().ShouldBeEmpty();

    // The attach endpoint's own refusals come before it touches any provider but the workspace's, so the others are not supplied.
    private sealed class Probe : AttachWorkspaceResourceEndpointBase
    {
        public Probe(IWorkspaceConfigurationProvider workspaces)
            : base(NullLogger<AttachWorkspaceResourceEndpointBase>.Instance, workspaces, null!, null!, null!, null!)
        {
        }

        public Task<IGenericResult<WorkspaceMapNodeDto>> Attach(string workspace, string kind, string relationship)
            => Create(new AttachWorkspaceResourceRequest { Name = workspace, ResourceType = kind, ResourceId = Guid.NewGuid(), Relationship = relationship }, CancellationToken.None);
    }
}
