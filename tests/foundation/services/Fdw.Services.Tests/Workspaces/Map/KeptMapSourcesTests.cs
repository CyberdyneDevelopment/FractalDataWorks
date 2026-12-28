using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Data;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Workspaces.Endpoints;
using Fdw.Services.Workspaces.Results;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Tests.Workspaces.Map;

/// <summary>The map and the lineage of everything read the estate's members once between them, from what the configuration gateway keeps.</summary>
[Collection(nameof(ServicesTestCollection))]
public class KeptMapSourcesTests
{
    [Fact]
    public async Task TheMembersOfEverythingAreReadOnceForTwoWalks()
    {
        var stores = Stores(Store("Warehouse"), Store("Landing"));
        var gateways = Gateways(new KeepingGateway(keepsEmpty: true));

        // Two requests: each has sources of its own, over one gateway.
        var first = await Walk(Sources(stores).KeptBy(gateways));
        var second = await Walk(Sources(stores).KeptBy(gateways));

        first.Names.ShouldBe(["Warehouse", "Landing"]);
        second.Names.ShouldBe(["Warehouse", "Landing"]);
        stores.Verify(s => s.Get(0, MapSources.PageSize, ConfigurationLevels.RecordOnly, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SourcesThatKeepNothingReadEveryTime()
    {
        var stores = Stores(Store("Warehouse"));

        _ = await Walk(Sources(stores));
        _ = await Walk(Sources(stores));

        stores.Verify(s => s.Get(0, MapSources.PageSize, ConfigurationLevels.RecordOnly, It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task AGatewayThatKeepsNoValuesIsReadThroughEveryTime()
    {
        var stores = Stores(Store("Warehouse"));
        var gateways = Gateways(new Mock<IConfigurationGateway>().Object);

        _ = await Walk(Sources(stores).KeptBy(gateways));
        var second = await Walk(Sources(stores).KeptBy(gateways));

        second.Names.ShouldBe(["Warehouse"]);
        stores.Verify(s => s.Get(0, MapSources.PageSize, ConfigurationLevels.RecordOnly, It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task AFailedReadFailsTheWalkAndIsNotKept()
    {
        var stores = new Mock<IDataStoreConfigurationProvider>();
        var failure = GenericResult.Failure(WorkspacesResultCodes.ByName("MapRequestInvalid"), ResultDetails.Create("reason", "the stores could not be read"));
        stores.SetupSequence(s => s.Get(0, MapSources.PageSize, ConfigurationLevels.RecordOnly, It.IsAny<CancellationToken>()))
            .ReturnsAsync(failure.ToNewResult<ConfigurationPage<IDataStoreImplementationConfiguration>>())
            .ReturnsAsync(Page(Store("Warehouse")));
        var gateways = Gateways(new KeepingGateway(keepsEmpty: true));

        var first = await Walk(Sources(stores).KeptBy(gateways));
        var second = await Walk(Sources(stores).KeptBy(gateways));

        first.Names.ShouldBeEmpty();
        first.State.Outcome.IsFailure.ShouldBeTrue();
        second.Names.ShouldBe(["Warehouse"]);
        second.State.Outcome.IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    public async Task AnEstateWithNoMemberIsKeptWhenTheGatewayKeepsAnEmptyRead(bool keepsEmpty, int reads)
    {
        var stores = Stores();
        var gateways = Gateways(new KeepingGateway(keepsEmpty));

        var first = await Walk(Sources(stores).KeptBy(gateways));
        var second = await Walk(Sources(stores).KeptBy(gateways));

        first.Names.ShouldBeEmpty();
        first.State.Outcome.IsSuccess.ShouldBeTrue();
        second.Names.ShouldBeEmpty();
        second.State.Outcome.IsSuccess.ShouldBeTrue();
        stores.Verify(s => s.Get(0, MapSources.PageSize, ConfigurationLevels.RecordOnly, It.IsAny<CancellationToken>()), Times.Exactly(reads));
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    public async Task AStoreReadByNameIsKeptAndOneThatIsNotThereIsKeptWhenTheGatewayKeepsAnEmptyRead(bool keepsEmpty, int reads)
    {
        var stores = new Mock<IDataStoreConfigurationProvider>();
        stores.Setup(s => s.Get("Warehouse", 2, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IDataStoreImplementationConfiguration>.Success(Store("Warehouse")));
        stores.Setup(s => s.Get("Gone", 2, It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IDataStoreImplementationConfiguration>.Success(null!));
        var sources = Sources(stores).KeptBy(Gateways(new KeepingGateway(keepsEmpty)));
        var ct = TestContext.Current.CancellationToken;

        (await sources.Store("Warehouse", 2, ct)).Value.ShouldNotBeNull().Name.ShouldBe("Warehouse");
        (await sources.Store("Warehouse", 2, ct)).Value.ShouldNotBeNull().Name.ShouldBe("Warehouse");
        var gone = await sources.Store("Gone", 2, ct);
        var goneAgain = await sources.Store("Gone", 2, ct);

        gone.IsSuccess.ShouldBeTrue();
        gone.Value.ShouldBeNull();
        goneAgain.IsSuccess.ShouldBeTrue();
        goneAgain.Value.ShouldBeNull();
        stores.Verify(s => s.Get("Warehouse", 2, It.IsAny<CancellationToken>()), Times.Once);
        stores.Verify(s => s.Get("Gone", 2, It.IsAny<CancellationToken>()), Times.Exactly(reads));
    }

    private static async Task<(List<string> Names, MapState State)> Walk(MapSources sources)
    {
        var state = new MapState();
        var names = new List<string>();
        await foreach (var store in new EverythingMapSelection().DataStores(sources, state, TestContext.Current.CancellationToken))
            names.Add(store.Name);
        return (names, state);
    }

    private static MapSources Sources(Mock<IDataStoreConfigurationProvider> stores)
        => new(null!, stores.Object, null!, null!, null!, CategoryProviders.Empty());

    private static Mock<IDataStoreConfigurationProvider> Stores(params IDataStoreImplementationConfiguration[] held)
    {
        var stores = new Mock<IDataStoreConfigurationProvider>();
        stores.Setup(s => s.Get(0, MapSources.PageSize, ConfigurationLevels.RecordOnly, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Page(held));
        return stores;
    }

    private static IGenericResult<ConfigurationPage<IDataStoreImplementationConfiguration>> Page(params IDataStoreImplementationConfiguration[] held)
        => GenericResult<ConfigurationPage<IDataStoreImplementationConfiguration>>.Success(
            new ConfigurationPage<IDataStoreImplementationConfiguration>(0, MapSources.PageSize, hasMore: false, _ => held.ToAsyncEnumerable()));

    private static IDataStoreImplementationConfiguration Store(string name)
    {
        var store = new Mock<IDataStoreImplementationConfiguration>();
        store.SetupGet(s => s.Name).Returns(name);
        return store.Object;
    }

    private static IConfigurationGatewayProvider Gateways(IConfigurationGateway gateway)
    {
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(g => g.Get(PlatformConnection.Name)).Returns(GenericResult<IConfigurationGateway>.Success(gateway));
        return gateways.Object;
    }

    // Keeps what it is asked to, as the gateway does: never a failure, nor a value that is not worth keeping, and a list with nothing in it only when it
    // keeps an empty read. No test here reads through it.
    private sealed class KeepingGateway(bool keepsEmpty) : IConfigurationGateway, IDerivedConfigurationCache
    {
        private readonly Dictionary<(string Name, Type Kind), object> _kept = [];

        public string ConnectionName => PlatformConnection.Name;

        public IReadOnlyList<IDataStore> DataStores => [];

        /// <inheritdoc/>
        public Guid? SystemContextTenant => null;

        /// <inheritdoc/>
        public Guid? ActiveTenant => null;

        public async Task<IGenericResult<T>> Derive<T>(
            string name, Func<Task<IGenericResult<T>>> build, Func<T, bool> isWorthKeeping, CancellationToken cancellationToken = default)
        {
            if (_kept.TryGetValue((name, typeof(T)), out var kept)) return (IGenericResult<T>)kept;

            var built = await build();
            if (built.IsSuccess && (keepsEmpty || built.Value is not IEnumerable<object> list || list.Any()) && isWorthKeeping(built.Value!)) _kept[(name, typeof(T))] = built;
            return built;
        }

        public void InvalidateCachedResults(DataStoreTarget target) => throw new NotSupportedException();

        public Task<IGenericResult<T>> Execute<T>(IDataCommand command, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IGenericResult<T>> Execute<T>(IDataCommand command, DataStoreTarget target, bool useCache, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IGenericResult<T>> Execute<T>(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IGenericResult<T>> Execute<T>(IDataCommand command, DataSetTarget target, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IGenericResult> Execute(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IGenericResult<IEnumerable<object>>> Execute(IDataCommand command, DataStoreTarget target, Type rowType, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IGenericResult<IRecordSource<DataRecord>>> OpenRecordSource(IDataCommand command, DataStoreTarget target, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IGenericResult<IRecordSource<DataRecord>>> OpenRecordSource(IDataCommand command, DataSetTarget target, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IGenericResult<T>> Execute<T>(IVectorizedDataCommand<T> command, DataStoreTarget target, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<IGenericResult<IDataGatewayTransaction>> BeginTransaction(string connectionName, CancellationToken cancellationToken = default) => throw new NotSupportedException();

        string IPlatformService.Id => nameof(KeepingGateway);

        string IPlatformService.ServiceType => "DataGateway";

        bool IPlatformService.IsAvailable => true;

        Task<IGenericResult<T>> IGenericService.Execute<T>(IGenericCommand command, CancellationToken cancellationToken) => throw new NotSupportedException();

        Task<IGenericResult> IGenericService.Execute(IGenericCommand command, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
