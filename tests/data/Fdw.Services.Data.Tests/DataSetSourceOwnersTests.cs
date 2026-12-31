using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Documents.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Etl;
using Fdw.Services.Data.Execution;
using Fdw.Services.Data.Limits;
using Fdw.Services.Data.Logging;
using Fdw.Services.Data.Results;
using Fdw.Services.Data.Transformations;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// A data set of a tenant runs only over data stores and connections of that tenant and over data sets of that tenant or the platform, whoever reads it; a data
/// set of the platform runs over what it names.
/// </summary>
public sealed class DataSetSourceOwnersTests
{
    private const string OwnStore = "OwnStore";
    private const string PlatformStore = "PlatformStore";
    private const string DeclaredStore = "PlatformConfiguration";
    private const string StoreOverPlatformConnection = "OwnStoreOverPlatformConnection";
    private const string OwnConnection = "OwnConnection";
    private const string PlatformConnection = "PlatformConnection";
    private const string OwnSet = "OwnSet";
    private const string PlatformSet = "PlatformSet";
    private const string OthersSet = "OthersSet";

    private static readonly Guid Tenant = Guid.Parse("0193a4f1-7c2e-7b10-9a33-5f0e2b9c4d18");
    private static readonly Guid OtherTenant = Guid.Parse("0193a4f1-7c2e-7b10-9a33-5f0e2b9c4d19");

    private readonly Dictionary<Guid, Guid> _owners = [];
    private readonly Mock<IDataSetConfigurationProvider> _dataSets = new();
    private readonly Mock<IDomainConfigurationProvider<IDataStoreImplementationConfiguration>> _stores = new();
    private readonly Mock<IDataStoreProvider> _declared = new();
    private readonly Mock<IConnectionConfigurationProvider> _connections = new();
    private readonly Mock<IConnectionTenants> _connectionTenants = new();

    public DataSetSourceOwnersTests()
    {
        _dataSets.As<IDomainConfigurationProvider>().Setup(p => p.TenantOf(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync((Guid id, CancellationToken _) => Owner(id));
        _stores.As<IDomainConfigurationProvider>().Setup(p => p.TenantOf(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync((Guid id, CancellationToken _) => Owner(id));
        _connectionTenants.Setup(p => p.TenantOf(It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ReturnsAsync((Guid id, CancellationToken _) => Owner(id));
        _declared.Setup(p => p.GetReference(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string name, CancellationToken _) => Failure.From(CacheChangeLog<DataSetSourceOwnersTests>.ReadFailed(NullLogger<DataSetSourceOwnersTests>.Instance, name)));
        _declared.Setup(p => p.GetReference(DeclaredStore, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataStoreReference>.Succeeded(new DataStoreReference(DeclaredStore, Guid.NewGuid(), true)));

        var own = Connection(OwnConnection, Tenant);
        var platforms = Connection(PlatformConnection, PlatformTenants.GlobalTenant);
        Store(OwnStore, Tenant, own);
        Store(PlatformStore, PlatformTenants.GlobalTenant, platforms);
        Store(StoreOverPlatformConnection, Tenant, platforms);
        Set(OwnSet, Tenant);
        Set(PlatformSet, PlatformTenants.GlobalTenant);
        Set(OthersSet, OtherTenant);
    }

    [Theory]
    [InlineData(OwnStore, true)]
    [InlineData(PlatformStore, false)]
    [InlineData(StoreOverPlatformConnection, false)]
    [InlineData(DeclaredStore, false)]
    public async Task ATenantsDataSetReadsOnlyDataStoresAndConnectionsOfItsTenant(string store, bool admitted)
        => Judged(await Admit(Simple(Tenant, source => source.DataStoreName = store)), admitted);

    [Theory]
    [InlineData(OwnConnection, true)]
    [InlineData(PlatformConnection, false)]
    public async Task ASourceThatNamesNoDataStoreIsJudgedByItsConnection(string connection, bool admitted)
        => Judged(await Admit(Simple(Tenant, source => source.ConnectionName = connection)), admitted);

    // A grant is given for a purpose and may name a folder. The document store keeps to both; a data set reads the whole connection.
    [Theory]
    [InlineData(null)]
    [InlineData("files-of-the-tenant")]
    public async Task AConnectionGrantedToTheTenantOpensItsDocumentStoreAndNoDataSet(string? folder)
    {
        var organization = Guid.NewGuid();
        var grant = new ConnectionGrantImplementationConfiguration
        {
            Id = Guid.NewGuid(), GranteeTenantId = Tenant, ConnectionName = PlatformConnection, Purpose = "Documents", FolderPath = folder,
        };
        var assignment = new ConnectionAssignmentImplementationConfiguration { Id = Guid.NewGuid(), OrganizationId = organization, Purpose = "Documents", GrantId = grant.Id };
        var grants = new Mock<IConnectionGrantConfigurationProvider>();
        grants.Setup(p => p.Get(grant.Id, It.IsAny<CancellationToken>())).ReturnsAsync(Result<IConnectionGrantImplementationConfiguration>.Succeeded(grant));
        var assignments = new Mock<IConnectionAssignmentConfigurationProvider>();
        assignments.Setup(p => p.Find(It.IsAny<Func<ConnectionAssignmentImplementationConfiguration, bool>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<ConnectionAssignmentImplementationConfiguration>>.Succeeded([assignment]));
        var documents = new Mock<IDocumentConnectionProvider>();
        documents.Setup(p => p.Get(PlatformConnection, It.IsAny<CancellationToken>())).ReturnsAsync(Result<IDocumentConnection>.Succeeded(new Mock<IDocumentConnection>().Object));

        var store = await new DocumentStores(assignments.Object, grants.Object, documents.Object, null, NullLogger<DocumentStores>.Instance)
            .For(organization, "Documents", TestContext.Current.CancellationToken);

        store.IsSuccess.ShouldBeTrue(store.CurrentMessage);
        Judged(await Admit(Simple(Tenant, source => source.ConnectionName = PlatformConnection)), false);
        Judged(await Admit(Simple(Tenant, source => source.DataStoreName = StoreOverPlatformConnection)), false);
    }

    [Theory]
    [InlineData(OwnSet, true)]
    [InlineData(PlatformSet, true)]
    [InlineData(OthersSet, false)]
    public async Task ATenantsDataSetReadsDataSetsOfItsTenantAndOfThePlatform(string set, bool admitted)
        => Judged(await Admit(Simple(Tenant, source => source.SourceDataSetName = set)), admitted);

    [Fact]
    public async Task EverySourceIsJudgedAndNotOnlyTheFirst()
    {
        var set = Simple(Tenant, source => source.DataStoreName = OwnStore);
        set.Sources.Add(new DataSetSourceConfiguration { SourceName = "second", DataStoreName = PlatformStore, ContainerName = "Rows" });

        Judged(await Admit(set), false);
    }

    [Theory]
    [InlineData("container", OwnStore, true)]
    [InlineData("container", PlatformStore, false)]
    [InlineData("sql", PlatformStore, false)]
    [InlineData("lookup", OwnStore, true)]
    [InlineData("lookup", PlatformStore, false)]
    [InlineData("set", PlatformSet, true)]
    [InlineData("set", OthersSet, false)]
    [InlineData("table", PlatformSet, true)]
    [InlineData("table", OthersSet, false)]
    public async Task ATenantsGraphIsJudgedByEverythingItsComponentsRead(string reads, string name, bool admitted)
        => Judged(await Admit(Graph(Tenant, reads, name)), admitted);

    [Theory]
    [InlineData("FFFFFFFF-FFFF-FFFF-FFFF-FFFFFFFFFFFF")]
    [InlineData("EEEEEEEE-EEEE-EEEE-EEEE-EEEEEEEEEEEE")]
    [InlineData("DDDDDDDD-DDDD-DDDD-DDDD-DDDDDDDDDDDD")]
    public async Task ADataSetOfThePlatformRunsOverWhatItNames(string platform)
    {
        var admitted = await Admit(Simple(Guid.Parse(platform), source => source.DataStoreName = PlatformStore));

        admitted.IsSuccess.ShouldBeTrue(admitted.CurrentMessage);
        _connectionTenants.Verify(p => p.TenantOf(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ADataSetWhoseOwnerCannotBeReadIsNotRun()
    {
        var set = Simple(Tenant, source => source.DataStoreName = OwnStore);
        _owners.Remove(set.Id);

        (await Admit(set)).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task ADataStoreThatIsNotThereOrWhoseOwnerCannotBeReadIsNotRead()
    {
        (await Admit(Simple(Tenant, source => source.DataStoreName = "Gone"))).IsFailure.ShouldBeTrue();

        var store = (await _stores.Object.Get(OwnStore, ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, TestContext.Current.CancellationToken)).ShouldHaveSucceeded();
        _owners.Remove(store.Id);
        (await Admit(Simple(Tenant, source => source.DataStoreName = OwnStore))).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task AHostThatCannotSayWhoseAConnectionIsRunsNoTenantsDataSetOverADataStore()
    {
        var owners = new DataSetSourceOwners(_dataSets.Object, _stores.Object, _declared.Object, _connections.Object, null, NullLogger<DataSetSourceOwners>.Instance);

        (await owners.Admit(Simple(Tenant, source => source.DataStoreName = OwnStore), TestContext.Current.CancellationToken)).IsFailure.ShouldBeTrue();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task BothGatewaysAskForAPersonAndForTheSystemContext(bool etl, bool system)
    {
        var set = Graph(Tenant, "container", PlatformStore);
        _dataSets.Setup(p => p.Get(set.Name, It.IsAny<CancellationToken>())).ReturnsAsync(Result<IDataSetImplementationConfiguration>.Succeeded(set));
        var runner = new Mock<IGraphDataSetRunner>();

        var read = await Gateway(etl, DeclaredStoreDoubles.Caller(system), runner.Object).Execute<IEnumerable<Dictionary<string, object?>>>(
            new QueryCommand<Dictionary<string, object?>>(), new DataSetTarget(set.Name), TestContext.Current.CancellationToken);
        var opened = await Gateway(etl, DeclaredStoreDoubles.Caller(system), runner.Object).OpenRecordSource(
            new QueryCommand<Dictionary<string, object?>>(), new DataSetTarget(set.Name), TestContext.Current.CancellationToken);

        read.Code.ShouldBeSameAs(DataServiceResultCodes.ByName("DataSetSourceNotOwn"));
        opened.Code.ShouldBeSameAs(DataServiceResultCodes.ByName("DataSetSourceNotOwn"));
        runner.Verify(r => r.Read(It.IsAny<IDataGateway>(), It.IsAny<IGraphDataSetConfiguration>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ATenantsDataSetOverItsOwnDataStoreStillRuns(bool etl)
    {
        var set = Graph(Tenant, "container", OwnStore);
        _dataSets.Setup(p => p.Get(set.Name, It.IsAny<CancellationToken>())).ReturnsAsync(Result<IDataSetImplementationConfiguration>.Succeeded(set));
        IReadOnlyList<IDictionary<string, object?>> rows = [new Dictionary<string, object?>(StringComparer.Ordinal) { ["Id"] = 1 }];
        var runner = new Mock<IGraphDataSetRunner>();
        runner.Setup(r => r.Read(It.IsAny<IDataGateway>(), It.IsAny<IGraphDataSetConfiguration>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IReadOnlyList<IDictionary<string, object?>>>.Succeeded(rows));

        var read = await Gateway(etl, DeclaredStoreDoubles.Caller(false), runner.Object).Execute<IEnumerable<Dictionary<string, object?>>>(
            new QueryCommand<Dictionary<string, object?>>(), new DataSetTarget(set.Name), TestContext.Current.CancellationToken);

        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        read.ShouldHaveSucceeded().Count().ShouldBe(1);
    }

    private static void Judged(Result result, bool admitted)
    {
        result.IsSuccess.ShouldBe(admitted, result.CurrentMessage);
        if (!admitted)
        {
            result.Code.ShouldBeSameAs(DataServiceResultCodes.ByName("DataSetSourceNotOwn"));
        }
    }

    private Task<Result> Admit(IDataSetImplementationConfiguration set)
        => new DataSetSourceOwners(_dataSets.Object, _stores.Object, _declared.Object, _connections.Object, _connectionTenants.Object, NullLogger<DataSetSourceOwners>.Instance)
            .Admit(set, TestContext.Current.CancellationToken);

    private IDataGateway Gateway(bool etl, IAuthenticationContextAccessor caller, IGraphDataSetRunner runner)
    {
        var gateways = new Mock<IConfigurationGatewayProvider>().Object;
        var limits = new Mock<IConnectionLimitResolver>().Object;
        var connections = new Mock<IDataConnectionProvider>().Object;
        var transformations = new FieldMappingTransformationResolver(
            gateways,
            new TransformationConfigurationProvider(
                NullLogger<TransformationConfigurationProvider>.Instance, gateways, "PlatformConfiguration", "transform", "Transformation",
                TransformationDescriptionDoubles.Writer(), TransformationDescriptionDoubles.Queries(), Mock.Of<Fdw.Services.Configuration.IRunContentSaveGate>()));
        return etl
            ? new EtlDataGateway(
                NullLoggerFactory.Instance, connections, Mock.Of<IPlatformConnectionProvider>(), _dataSets.Object, _stores.Object, limits, new ConnectionLimitCounterStore(), transformations,
                dataStoreProvider: _declared.Object, authenticationContextAccessor: caller, graphRunner: runner, connectionTenants: _connectionTenants.Object)
            : new DataGatewayService(
                NullLoggerFactory.Instance, connections, Mock.Of<IPlatformConnectionProvider>(), _dataSets.Object, _stores.Object, limits, new ConnectionLimitCounterStore(), transformations,
                dataStoreProvider: _declared.Object, authenticationContextAccessor: caller, graphRunner: runner, connectionTenants: _connectionTenants.Object);
    }

    private Result<Guid> Owner(Guid id)
        => _owners.TryGetValue(id, out var tenant) ? Result<Guid>.Succeeded(tenant) : Failure.From(CacheChangeLog<DataSetSourceOwnersTests>.ReadFailed(NullLogger<DataSetSourceOwnersTests>.Instance, "no owner was read"));

    private Guid Connection(string name, Guid tenant)
    {
        var id = Guid.NewGuid();
        _owners[id] = tenant;
        var connection = new Mock<IConnectionImplementationConfiguration>();
        connection.SetupGet(c => c.Id).Returns(id);
        connection.SetupGet(c => c.Name).Returns(name);
        _connections.Setup(p => p.Get(name, It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IConnectionImplementationConfiguration>.Succeeded(connection.Object));
        return id;
    }

    private void Store(string name, Guid tenant, Guid connectionId)
    {
        var store = new DataStoreImplementationConfiguration { Id = Guid.NewGuid(), Name = name, ConnectionId = connectionId };
        _owners[store.Id] = tenant;
        _stores.Setup(p => p.Get(name, It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataStoreImplementationConfiguration>.Succeeded(store));
        _declared.Setup(p => p.GetReference(name, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataStoreReference>.Succeeded(new DataStoreReference(name, connectionId, false)));
    }

    private void Set(string name, Guid tenant)
    {
        var set = new SimpleDataSetConfiguration { Id = Guid.NewGuid(), Name = name, Implementation = "Simple" };
        _owners[set.Id] = tenant;
        _dataSets.Setup(p => p.Get(name, It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataSetImplementationConfiguration>.Succeeded(set));
    }

    private SimpleDataSetConfiguration Simple(Guid tenant, Action<DataSetSourceConfiguration> named)
    {
        var source = new DataSetSourceConfiguration { SourceName = "first", ContainerName = "Rows" };
        named(source);
        var set = new SimpleDataSetConfiguration { Id = Guid.NewGuid(), Name = "Judged", Implementation = "Simple", Sources = [source] };
        _owners[set.Id] = tenant;
        return set;
    }

    private GraphDataSetConfiguration Graph(Guid tenant, string reads, string name)
    {
        var graph = new GraphDataSetConfiguration { Id = Guid.NewGuid(), Name = "JudgedGraph", Implementation = "Graph", FieldsOutComponent = "src", FieldsOutOutput = "output" };
        graph.Components.Add(Component(reads, name));
        graph.GraphFields.Add(new GraphDataSetFieldConfiguration { Id = Guid.NewGuid(), Name = "Id", FedByComponent = "src", FedByField = "Id" });
        _owners[graph.Id] = tenant;
        return graph;
    }

    private static GraphDataSetComponentConfiguration Component(string reads, string name) => reads switch
    {
        "container" => new GraphDataSetComponentConfiguration { Name = "src", ComponentType = "ContainerSource", DataStoreName = name, PathName = "dbo", ContainerName = "Rows" },
        "sql" => new GraphDataSetComponentConfiguration { Name = "src", ComponentType = "SqlSource", DataStoreName = name },
        "set" => new GraphDataSetComponentConfiguration { Name = "src", ComponentType = "DataSetSource", DataSetName = name },
        "lookup" => Staged(new GraphDataSetStageConfiguration
        {
            Lookups = [new GraphDataSetStageLookupConfiguration { LookupDataStoreName = name, LookupDataStorePath = "dbo", LookupContainerName = "Rows" }],
        }),
        _ => Staged(new GraphDataSetStageConfiguration
        {
            ComputeTables = [new GraphDataSetStageComputeTableConfiguration { TableName = "t", FromKind = "DataSet", FromName = name }],
        }),
    };

    private static GraphDataSetComponentConfiguration Staged(GraphDataSetStageConfiguration stage)
    {
        var component = new GraphDataSetComponentConfiguration { Name = "src", ComponentType = "Compute" };
        component.Stages.Add(stage);
        return component;
    }
}
