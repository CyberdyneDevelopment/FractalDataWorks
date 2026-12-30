using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Connections;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// FDW-8740: a data path and a data container are held inside a data store, so no provider's delete unplaces them. The store's provider hears of each one a write removed, through the
/// child removal observer, and retires its workspace links in the write's unit as the kind that kind declares itself to be. A child type no kind declares fails the write.
/// </summary>
[Trait("Priority", "P0")]
[Trait("Category", "Workspaces")]
public sealed class DataStoreHeldItemLinksTests
{
    [Fact]
    public void TheStoreObservesExactlyTheChildTypesTheKindsDeclareAsHeldByAStore()
    {
        new Fixture().Provider.ObservedChildTypes.ShouldBe([typeof(DataPathConfiguration), typeof(DataContainerConfiguration)], ignoreOrder: true);
    }

    [Fact]
    public void EveryChildTypeTheStoreObservesIsAChildAMapperCascadesFromItsOwner()
    {
        var mappers = PocoMapperCollection.All().ToList();

        mappers.Any(mapper => mapper.CascadeChildren.Any(child => child.ChildType == typeof(DataPathConfiguration))).ShouldBeTrue();
        PocoMapperCollection.ByName(nameof(DataPathConfiguration)).CascadeChildren.Select(child => child.ChildType).ShouldContain(typeof(DataContainerConfiguration));
    }

    [Fact]
    public async Task RemovedPathsAreUnplacedAsTheKindDataPathOnceEach()
    {
        var fixture = new Fixture();
        var ids = new List<Guid> { Guid.NewGuid(), Guid.NewGuid() };

        var removed = await fixture.Provider.Removed(typeof(DataPathConfiguration), ids, await Fixture.Unit(), TestContext.Current.CancellationToken);

        removed.IsSuccess.ShouldBeTrue(removed.CurrentMessage);
        fixture.Placement.Unplaced.Select(request => (request.Kind, request.Id)).ShouldBe(ids.Select(id => ("DataPath", id)), ignoreOrder: true);
    }

    [Fact]
    public async Task RemovedContainersAreUnplacedAsTheKindDataContainerOnceEach()
    {
        var fixture = new Fixture();
        var ids = new List<Guid> { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };

        var removed = await fixture.Provider.Removed(typeof(DataContainerConfiguration), ids, await Fixture.Unit(), TestContext.Current.CancellationToken);

        removed.IsSuccess.ShouldBeTrue(removed.CurrentMessage);
        fixture.Placement.Unplaced.Select(request => (request.Kind, request.Id)).ShouldBe(ids.Select(id => ("DataContainer", id)), ignoreOrder: true);
    }

    [Fact]
    public async Task ARefusedUnplacementFailsTheRemovalWithTheRefusal()
    {
        var fixture = new Fixture { Refuses = true };

        var removed = await fixture.Provider.Removed(typeof(DataPathConfiguration), [Guid.NewGuid(), Guid.NewGuid()], await Fixture.Unit(), TestContext.Current.CancellationToken);

        removed.IsFailure.ShouldBeTrue();
        fixture.Placement.Unplaced.Count.ShouldBe(1);
    }

    [Fact]
    public async Task AChildTypeNoKindDeclaresFailsTheRemovalAndUnplacesNothing()
    {
        var fixture = new Fixture();

        var removed = await fixture.Provider.Removed(typeof(string), [Guid.NewGuid()], await Fixture.Unit(), TestContext.Current.CancellationToken);

        removed.IsFailure.ShouldBeTrue();
        fixture.Placement.Unplaced.ShouldBeEmpty();
    }

    private sealed class Fixture
    {
        public Fixture()
        {
            Provider = new DataStoreConfigurationProvider(
                NullLogger<DataStoreConfigurationProvider>.Instance, new Mock<IConfigurationGatewayProvider>().Object, "ConfigurationDb", "data", "DataStore", Placement,
                new Mock<IAuthenticationContextAccessor>().Object, new Mock<ICrossTenantChangePolicy>().Object,
                DataStoreDescriptionDoubles.Writer(), DataStoreDescriptionDoubles.Reader(), DataStoreDescriptionDoubles.Queries(),
                DataStoreDescriptionDoubles.Cited(Fdw.Services.Abstractions.CitedStates.Current), DataStoreDescriptionDoubles.Purposes());
            Placement.Refuses = () => Refuses;
        }

        public DataStoreConfigurationProvider Provider { get; }

        public RecordingPlacement Placement { get; } = new();

        public bool Refuses { get; init; }

        public static async Task<ConfigurationWriteScope> Unit()
        {
            var transaction = new Mock<IDataGatewayTransaction>();
            var gateway = new Mock<IConfigurationGateway>();
            gateway.SetupGet(g => g.DataStores).Returns([]);
            gateway.Setup(g => g.BeginTransaction("ConfigurationDb", It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<IDataGatewayTransaction>.Succeeded(transaction.Object));
            var begun = await ConfigurationWriteScope.Begin(gateway.Object, "ConfigurationDb", NullLogger<Fixture>.Instance, TestContext.Current.CancellationToken);
            return begun.ShouldHaveSucceeded().ShouldNotBeNull();
        }
    }

    // Records each unplacement the provider asks for and, when told to, refuses the first.
    private sealed class RecordingPlacement : IConfigurationPlacement
    {
        public List<PlacementRequest> Unplaced { get; } = [];

        public Func<bool> Refuses { get; set; } = () => false;

        public Task<Result> Place(PlacementRequest request, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
            => Task.FromResult(Result.Succeeded());

        public Task<Result> Unplace(PlacementRequest request, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
        {
            Unplaced.Add(request);
            return Task.FromResult(Refuses() && Unplaced.Count == 1 ? Failure.From(new GenericMessage("the placement refused")) : Result.Succeeded());
        }

        public Task<Result<bool>> JudgeDefaultPlace(PlacementRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(Result<bool>.Succeeded(true));

        public Task<Result> Reown(PlacementRequest request, Guid workspaceId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
            => Task.FromResult(Result.Succeeded());

        public Task<Result> Disown(PlacementRequest request, Guid workspaceId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
            => Task.FromResult(Result.Succeeded());

        public Task<Result<Guid>> ResolvePlace(PlacementRequest request, string place, CancellationToken cancellationToken = default)
            => Task.FromResult(Result<Guid>.Succeeded(Guid.Empty));

        public Task<Result> PlaceIn(PlacementRequest request, Guid workspaceId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
            => Task.FromResult(Result.Succeeded());

        public Task<Result<Fdw.Data.Abstractions.IFilterNode>> InWorkspace(IReadOnlyList<string> kinds, string workspace, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();
    }
}
