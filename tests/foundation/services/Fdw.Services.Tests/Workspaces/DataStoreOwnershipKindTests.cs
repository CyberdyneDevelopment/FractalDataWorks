using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;
using Fdw.Tests.Workspaces;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>
/// FDW-8980: the data store kind states that a store can be owned, is not released when its workspace is archived and has no release to decide, and owning a
/// data store through <see cref="IWorkspaceResourceOwners.Own"/> writes one Owns link and saves the workspace (it was refused as KindNotOwnable before).
/// </summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class DataStoreOwnershipKindTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces.FDW8980")]
    public void TheDataStoreKindStatesThatAStoreCanBeOwnedAndIsNotReleasedOnArchive()
    {
        var kind = WorkspaceItemTypes.ByName(DataStoreItemType.KindName);

        ReferenceEquals(kind, WorkspaceItemTypes.NotFound).ShouldBeFalse("the data store kind is declared");
        kind.CanBeOwned.ShouldBeTrue();
        kind.ReleasedOnArchive.ShouldBeFalse();
        kind.ReleaseIsDecided.ShouldBeFalse();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces.FDW8980")]
    public async Task OwningADataStoreWritesOneOwnsLinkAndSavesTheWorkspace()
    {
        var caller = new Mock<IAuthenticationContext>();
        caller.Setup(c => c.UserId).Returns(Guid.CreateVersion7().ToString("D"));
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.Setup(a => a.Current).Returns(caller.Object);
        var workspaces = new Mock<IWorkspaceConfigurationProvider>();
        workspaces
            .Setup(w => w.Update(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());
        var workspace = new Mock<IWorkspaceImplementationConfiguration>().WithDataContents();
        workspace.SetupGet(w => w.Name).Returns("Quakes");
        workspace.SetupGet(w => w.Domain).Returns("Workspace");
        workspace.SetupGet(w => w.Implementation).Returns("Workspace");
        var resources = new List<WorkspaceResourceConfiguration>();
        workspace.SetupGet(w => w.Resources).Returns(resources);
        var owners = new WorkspaceResourceOwners(
            Mock.Of<IConfigurationGatewayProvider>(), workspaces.Object, accessor.Object, "PlatformConfiguration", "workspace", NullLogger<WorkspaceResourceOwners>.Instance);
        var storeId = Guid.CreateVersion7();

        var owned = await owners.Own(workspace.Object, DataStoreItemType.KindName, storeId, "Weather store", TestContext.Current.CancellationToken);

        owned.IsSuccess.ShouldBeTrue(owned.CurrentMessage);
        var link = resources.ShouldHaveSingleItem();
        link.ResourceType.ShouldBe(DataStoreItemType.KindName);
        link.ResourceId.ShouldBe(storeId);
        link.Relationship.ShouldBe("Owns");
        workspaces.Verify(
            w => w.Update(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }
}
