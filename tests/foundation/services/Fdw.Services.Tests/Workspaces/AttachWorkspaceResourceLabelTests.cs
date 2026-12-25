using System;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Connections.Configuration;
using Fdw.Services.Connections;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Data;
using Fdw.Services.Data.Configuration;
using Fdw.Services.Workspaces;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Endpoints;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;
using Fdw.Tests.Workspaces;

namespace Fdw.Services.Tests.Workspaces;

/// <summary>
/// FDW-9321: the attach route takes the label of a resource from the package that owns its kind, so a workspace can own a data store through it (it was refused as
/// not attachable, with no route that could write the Owns link). A kind whose owner states no label is still refused as not attachable, and a resource that is not there, or
/// a variation that is not a data view, is refused as not found.
/// </summary>
[Collection(nameof(ServicesTestCollection))]
public sealed class AttachWorkspaceResourceLabelTests
{
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces.FDW9321")]
    public async Task ADataStoreIsAttachedAsOwnedAndTheAttachmentIsNamedByTheStore()
    {
        var storeId = Guid.CreateVersion7();
        var stores = Stores(new DataStoreDomainConfiguration { Id = storeId, Name = "Weather store" });
        var resources = new List<WorkspaceResourceConfiguration>();
        var workspaces = Workspaces(resources);
        var placement = Placement();

        var attached = await Probe(workspaces.Object, Labels(stores: stores.Object), placement.Object).Attach("Quakes", DataStoreItemType.KindName, storeId, "Owns");

        attached.IsSuccess.ShouldBeTrue(attached.CurrentMessage);
        var node = attached.Value.ShouldNotBeNull();
        node.Label.ShouldBe("Weather store");
        node.NodeType.ShouldBe(DataStoreItemType.KindName);
        node.Category.ShouldBe("Owns");
        var link = resources.ShouldHaveSingleItem();
        link.ResourceId.ShouldBe(storeId);
        link.Relationship.ShouldBe("Owns");
        link.Name.ShouldBe("Weather store");

        // FDW-9475 (scn4): attached as owned, the store has one owner. Its owning links in other workspaces are retired in the unit that writes this one.
        workspaces.Verify(
            w => w.UpdateAlongside(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<Func<ConfigurationWriteScope, CancellationToken, Task<IGenericResult>>>(), It.IsAny<CancellationToken>()), Times.Once);
        placement.Verify(
            p => p.Reown(It.Is<PlacementRequest>(r => r.Kind == DataStoreItemType.KindName && r.Id == storeId), WorkspaceId, It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task AnAttachAsOwnedWhoseOtherOwnersCannotBeRetiredFailsWhole()
    {
        var storeId = Guid.CreateVersion7();
        var stores = Stores(new DataStoreDomainConfiguration { Id = storeId, Name = "Weather store" });
        var workspaces = Workspaces([]);
        var placement = Placement(GenericResult.Failure(new GenericMessage("re-owning refused")));

        var attached = await Probe(workspaces.Object, Labels(stores: stores.Object), placement.Object).Attach("Quakes", DataStoreItemType.KindName, storeId, "Owns");

        // The workspace's own write and the re-owning are one unit: the refusal is the answer, and the provider rolls the unit back.
        attached.IsFailure.ShouldBeTrue();
        attached.CurrentMessage.ShouldBe("re-owning refused");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Workspaces")]
    public async Task AnAttachAsUsedLeavesTheThingsOwnersAsTheyAre()
    {
        var storeId = Guid.CreateVersion7();
        var stores = Stores(new DataStoreDomainConfiguration { Id = storeId, Name = "Weather store" });
        var workspaces = Workspaces([]);
        var placement = Placement();

        var attached = await Probe(workspaces.Object, Labels(stores: stores.Object), placement.Object).Attach("Quakes", DataStoreItemType.KindName, storeId, "Uses");

        attached.IsSuccess.ShouldBeTrue(attached.CurrentMessage);
        workspaces.Verify(
            w => w.Update(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
        placement.Verify(
            p => p.Reown(It.IsAny<PlacementRequest>(), It.IsAny<Guid>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task AnAttachAsOwnedMovesAThingFromAnOwnerTheCallerMayChange()
    {
        var storeId = Guid.CreateVersion7();
        var stores = Stores(new DataStoreDomainConfiguration { Id = storeId, Name = "Weather store" });
        var current = Workspace(Guid.CreateVersion7(), "Default");
        var workspaces = Workspaces([], current.Object);
        var placement = Placement();
        var access = Access(mayWriteCurrent: true);

        var attached = await Probe(workspaces.Object, Labels(stores: stores.Object), placement.Object, Owners(current.Object.Id), access.Object)
            .Attach("Quakes", DataStoreItemType.KindName, storeId, "Owns");

        // FDW-9475: the move changes both workspaces, so both are asked; the old owner's link is retired in the unit that writes the new one.
        attached.IsSuccess.ShouldBeTrue(attached.CurrentMessage);
        access.Verify(a => a.MayManageItems(current.Object, DataStoreItemType.KindName, It.IsAny<CancellationToken>()), Times.Once);
        placement.Verify(
            p => p.Reown(It.Is<PlacementRequest>(r => r.Id == storeId), WorkspaceId, It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task AnAttachAsOwnedOfAThingOwnedByAWorkspaceTheCallerMayNotChangeIsRefusedAndNothingIsWritten()
    {
        var storeId = Guid.CreateVersion7();
        var stores = Stores(new DataStoreDomainConfiguration { Id = storeId, Name = "Weather store" });
        var current = Workspace(Guid.CreateVersion7(), "Someone else's");
        var resources = new List<WorkspaceResourceConfiguration>();
        var workspaces = Workspaces(resources, current.Object);
        var placement = Placement();

        var attached = await Probe(workspaces.Object, Labels(stores: stores.Object), placement.Object, Owners(current.Object.Id), Access(mayWriteCurrent: false).Object)
            .Attach("Quakes", DataStoreItemType.KindName, storeId, "Owns");

        // A non-member of the current owner cannot take ownership by attaching Owns: a coded 403 (10xxxx), and nothing changes.
        attached.IsFailure.ShouldBeTrue();
        attached.Code!.Name.ShouldBe("WorkspaceOwnershipMoveNotPermitted");
        resources.ShouldBeEmpty();
        NothingWritten(workspaces, placement);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task AnAttachAsOwnedOfAThingOwnedByAWorkspaceTheCallerCannotSeeIsRefusedTheSameWay()
    {
        var storeId = Guid.CreateVersion7();
        var stores = Stores(new DataStoreDomainConfiguration { Id = storeId, Name = "Weather store" });
        var workspaces = Workspaces([]);
        var placement = Placement();

        var attached = await Probe(workspaces.Object, Labels(stores: stores.Object), placement.Object, Owners(Guid.CreateVersion7()))
            .Attach("Quakes", DataStoreItemType.KindName, storeId, "Owns");

        attached.IsFailure.ShouldBeTrue();
        attached.Code!.Name.ShouldBe("WorkspaceOwnershipMoveNotPermitted");
        NothingWritten(workspaces, placement);
    }

    private static void NothingWritten(Mock<IWorkspaceConfigurationProvider> workspaces, Mock<IConfigurationPlacement> placement)
    {
        workspaces.Verify(
            w => w.Update(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
        workspaces.Verify(
            w => w.UpdateAlongside(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<Func<ConfigurationWriteScope, CancellationToken, Task<IGenericResult>>>(), It.IsAny<CancellationToken>()), Times.Never);
        placement.Verify(
            p => p.Reown(It.IsAny<PlacementRequest>(), It.IsAny<Guid>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private static Mock<IWorkspaceImplementationConfiguration> Workspace(Guid id, string name)
    {
        var workspace = new Mock<IWorkspaceImplementationConfiguration>().WithDataContents();
        workspace.SetupGet(w => w.Id).Returns(id);
        workspace.SetupGet(w => w.Name).Returns(name);
        return workspace;
    }

    // The workspaces that own a thing now, as the owners service reads them.
    private static IWorkspaceResourceOwners Owners(params Guid[] owners)
    {
        var service = new Mock<IWorkspaceResourceOwners>();
        service
            .Setup(o => o.Owners(It.IsAny<string>(), It.IsAny<Guid>(), Tenant, It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, Guid resourceId, Guid _, CancellationToken _) =>
                GenericResult<IReadOnlyList<WorkspaceResourceOwner>>.Success([.. owners.Select(owner => new WorkspaceResourceOwner(Guid.CreateVersion7(), resourceId, owner))]));
        return service.Object;
    }

    // The caller may change the workspace it attaches to; whether it may change the one that owns the thing now is stated.
    private static Mock<IWorkspaceAccessPolicy> Access(bool mayWriteCurrent = true)
    {
        var access = new Mock<IWorkspaceAccessPolicy>();
        access
            .Setup(a => a.MayAddItems(It.Is<IWorkspaceImplementationConfiguration>(w => w.Id == WorkspaceId), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());
        access
            .Setup(a => a.MayManageItems(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IWorkspaceImplementationConfiguration workspace, string _, CancellationToken _) =>
                mayWriteCurrent || workspace.Id == WorkspaceId ? GenericResult.Success() : GenericResult.Failure(new GenericMessage("not a member")));
        return access;
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces.FDW9321")]
    public async Task ADataStoreThatIsNotThereIsRefusedAsNotFoundAndNothingIsSaved()
    {
        var resources = new List<WorkspaceResourceConfiguration>();
        var workspaces = Workspaces(resources);

        var attached = await Probe(workspaces.Object, Labels(stores: Stores().Object)).Attach("Quakes", DataStoreItemType.KindName, Guid.CreateVersion7(), "Owns");

        attached.IsFailure.ShouldBeTrue();
        attached.Code!.Name.ShouldBe("WorkspaceChildNotFound");
        resources.ShouldBeEmpty();
        workspaces.Verify(
            w => w.Update(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Workspaces.FDW9321")]
    public async Task AKindWhoseOwnerStatesNoLabelIsStillRefusedAsNotAttachable()
    {
        var label = await Probe(Workspaces([]).Object, Labels(stores: Stores().Object)).Label("Quakes", "Pipeline", Guid.CreateVersion7());

        label.IsFailure.ShouldBeTrue();
        label.Code!.Name.ShouldBe("WorkspaceItemTypeNotAttachable");
        label.Code.FormatClientMessage(label.Details)
            .ShouldBe("Workspace 'Quakes' rejected: a Pipeline cannot be attached yet; its kind is registered but no label resolver is wired for it");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Workspaces.FDW9321")]
    public async Task ADataViewIsLabelledByItsNameAndAScopedVariationIsNotADataView()
    {
        var view = new DataSetVariationDomainConfiguration { Id = Guid.CreateVersion7(), Name = "My view", VariationKind = VariationKinds.DataView };
        var scoped = new DataSetVariationDomainConfiguration { Id = Guid.CreateVersion7(), Name = "Quakes/Draft", VariationKind = VariationKinds.Scoped };
        var variations = new Mock<IDataSetVariationConfigurationProvider>();
        variations
            .Setup(v => v.Get(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<DataSetVariationDomainConfiguration>>.Success([view, scoped]));
        var endpoint = Probe(Workspaces([]).Object, Labels(variations: variations.Object));

        var named = await endpoint.Label("Quakes", DataViewItemType.KindName, view.Id);
        var refused = await endpoint.Label("Quakes", DataViewItemType.KindName, scoped.Id);

        named.IsSuccess.ShouldBeTrue(named.CurrentMessage);
        named.Value.ShouldBe("My view");
        refused.IsFailure.ShouldBeTrue();
        refused.Code!.Name.ShouldBe("WorkspaceChildNotFound");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Workspaces.FDW9321")]
    public async Task ManyDataStoresAreLabelledByOneRead()
    {
        var one = new DataStoreDomainConfiguration { Id = Guid.CreateVersion7(), Name = "One" };
        var two = new DataStoreDomainConfiguration { Id = Guid.CreateVersion7(), Name = "Two" };
        var stores = Stores(one, two);

        var labels = await new DataStoreSubjectLabelSource(() => stores.Object).Labels([one.Id, two.Id, Guid.CreateVersion7()], TestContext.Current.CancellationToken);

        labels.IsSuccess.ShouldBeTrue(labels.CurrentMessage);
        labels.Value.ShouldNotBeNull().Count.ShouldBe(2);
        labels.Value[one.Id].ShouldBe("One");
        labels.Value[two.Id].ShouldBe("Two");
        stores.Verify(s => s.Get(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    private static WorkspaceSubjectLabels Labels(IDataStoreConfigurationProvider? stores = null, IDataSetVariationConfigurationProvider? variations = null)
    {
        var sources = new List<IWorkspaceSubjectLabelSource>();
        if (stores is not null)
            sources.Add(new DataStoreSubjectLabelSource(() => stores));

        if (variations is not null)
            sources.Add(new DataViewSubjectLabelSource(() => variations));

        return new WorkspaceSubjectLabels(sources, NullLogger<WorkspaceSubjectLabels>.Instance);
    }

    private static Mock<IDataStoreConfigurationProvider> Stores(params DataStoreDomainConfiguration[] stores)
    {
        var provider = new Mock<IDataStoreConfigurationProvider>();
        provider
            .Setup(s => s.Get(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<DataStoreDomainConfiguration>>.Success(stores));
        return provider;
    }

    private static readonly Guid WorkspaceId = Guid.Parse("00000000-0000-0000-0000-00000000a7a1");

    private static readonly Guid Tenant = Guid.Parse("00000000-0000-0000-0000-00000000a7e1");

    // A placement whose re-owning answers as stated.
    private static Mock<IConfigurationPlacement> Placement(IGenericResult? reowned = null)
    {
        var placement = new Mock<IConfigurationPlacement>();
        placement
            .Setup(p => p.Reown(It.IsAny<PlacementRequest>(), It.IsAny<Guid>(), It.IsAny<ConfigurationWriteScope>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(reowned ?? GenericResult.Success());
        return placement;
    }

    // The workspace attached to, "Quakes", and those that own a thing now, read as the caller sees them.
    private static Mock<IWorkspaceConfigurationProvider> Workspaces(List<WorkspaceResourceConfiguration> resources, params IWorkspaceImplementationConfiguration[] visible)
    {
        var workspace = new Mock<IWorkspaceImplementationConfiguration>().WithDataContents();
        workspace.SetupGet(w => w.Id).Returns(WorkspaceId);
        workspace.SetupGet(w => w.Name).Returns("Quakes");
        workspace.SetupGet(w => w.Domain).Returns("Workspace");
        workspace.SetupGet(w => w.Implementation).Returns("Workspace");
        workspace.SetupGet(w => w.Resources).Returns(resources);
        var workspaces = new Mock<IWorkspaceConfigurationProvider>();
        workspaces
            .Setup(w => w.Get("Quakes", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IWorkspaceImplementationConfiguration>.Success(workspace.Object));
        workspaces
            .Setup(w => w.Get(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<Guid> ids, int _, ConfigurationReadOptions _, CancellationToken _) =>
                GenericResult<IReadOnlyList<IWorkspaceImplementationConfiguration>>.Success([.. visible.Where(owner => ids.Contains(owner.Id))]));
        workspaces
            .Setup(w => w.Update(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult.Success());

        // The unit is the provider's: what is written alongside the workspace is asked in it, and its answer is the write's answer.
        workspaces
            .Setup(w => w.UpdateAlongside(It.IsAny<IWorkspaceImplementationConfiguration>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<Func<ConfigurationWriteScope, CancellationToken, Task<IGenericResult>>>(), It.IsAny<CancellationToken>()))
            .Returns((IWorkspaceImplementationConfiguration _, string _, string _, string _, Func<ConfigurationWriteScope, CancellationToken, Task<IGenericResult>> alongside, CancellationToken token)
                => alongside(null!, token));
        return workspaces;
    }

    private static AttachProbe Probe(
        IWorkspaceConfigurationProvider workspaces, IWorkspaceSubjectLabels labels, IConfigurationPlacement? placement = null,
        IWorkspaceResourceOwners? owners = null, IWorkspaceAccessPolicy? access = null)
    {
        var caller = new Mock<IAuthenticationContext>();
        caller.Setup(c => c.UserId).Returns(Guid.CreateVersion7().ToString("D"));
        caller.Setup(c => c.ActiveTenantId).Returns(Tenant);
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.Setup(a => a.Current).Returns(caller.Object);
        return new AttachProbe(workspaces, access ?? Access().Object, labels, accessor.Object, placement ?? Placement().Object, owners ?? Owners());
    }

    private sealed class AttachProbe : AttachWorkspaceResourceEndpointBase
    {
        public AttachProbe(
            IWorkspaceConfigurationProvider workspaces, IWorkspaceAccessPolicy access, IWorkspaceSubjectLabels labels, IAuthenticationContextAccessor authContext,
            IConfigurationPlacement placement, IWorkspaceResourceOwners owners)
            : base(NullLogger<AttachWorkspaceResourceEndpointBase>.Instance, workspaces, access, labels, authContext, placement, owners)
        {
        }

        public Task<IGenericResult<WorkspaceMapNodeDto>> Attach(string workspace, string kind, Guid resourceId, string relationship)
            => Create(new AttachWorkspaceResourceRequest { Name = workspace, ResourceType = kind, ResourceId = resourceId, Relationship = relationship }, CancellationToken.None);

        public Task<IGenericResult<string>> Label(string workspace, string kind, Guid resourceId)
            => ResolveResourceLabel(workspace, kind, resourceId, CancellationToken.None);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Workspaces")]
    public async Task AConnectionIsAttachedUnderItsOwnName()
    {
        var connection = new ConnectionDomainConfiguration { Id = Guid.CreateVersion7(), Name = "Weather database" };
        var connections = new Mock<IDomainRecordProvider<ConnectionDomainConfiguration>>();
        connections.Setup(c => c.Get(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<ConnectionDomainConfiguration>>.Success([connection]));
        var labels = new WorkspaceSubjectLabels([new ConnectionSubjectLabelSource(() => connections.Object)], NullLogger<WorkspaceSubjectLabels>.Instance);

        var attached = await Probe(Workspaces([]).Object, labels, Placement().Object).Attach("Quakes", ConnectionItemType.KindName, connection.Id, "Uses");

        attached.IsSuccess.ShouldBeTrue(attached.CurrentMessage);
        attached.Value.ShouldNotBeNull().Label.ShouldBe("Weather database");
        attached.Value.NodeType.ShouldBe("Connection");
    }
}
