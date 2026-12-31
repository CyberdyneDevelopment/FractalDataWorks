using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Data.DataContainers.Abstractions;
using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.RowSources.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Etl;
using Fdw.Services.Data.Limits;
using Fdw.Services.Data.Transformations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests.Federation;

/// <summary>
/// The steps of FederatedReadThroughAGateway.feature (FDW-8481): the host's federation settings are read from its configuration, registered, and the
/// gateway factory under test is activated by the container, as a host's registration activates it. The sources are stand-in connections.
/// </summary>
[Binding]
internal sealed class FederatedReadThroughAGatewaySteps : IDisposable
{
    private const string DataSet = "CustomerOrders";

    private readonly CapturingLoggerFactory _log = new();
    private readonly Dictionary<string, string> _stated = new(StringComparer.OrdinalIgnoreCase);
    private readonly Mock<IDataStoreProvider> _stores = new();
    private readonly Mock<IDataConnectionProvider> _connections = new();
    private FederatedDataSetConfiguration? _dataSet;
    private Result<IEnumerable<DataRecord>>? _read;

    public void Dispose() => _log.Dispose();

    [Given("a Federated data set over two data stores, stating no strategy, whose sources hold {int} and {int} rows in a union")]
    public void AFederatedDataSet(int orders, int customers)
        => _dataSet = new FederatedDataSetConfiguration
        {
            Name = DataSet,
            Implementation = "Federated",
            Fields = [new DataSetFieldConfiguration { Name = "Name", Ordinal = 0 }],
            Sources = [Source("Orders", "OrderStore", "Order", orders), Source("Customers", "CustomerStore", "Customer", customers)],
            SourceCombination = "Union",
            Joins = [],
        };

    [Given("the host states no federation setting")]
    public void NoSetting() => _stated.ShouldBeEmpty();

    [Given("the host states {string} as its default federation strategy")]
    public void DefaultStrategy(string strategy) => _stated[$"{FederationSettingsConfiguration.Section}:DefaultStrategy"] = strategy;

    [When("the data set is read through a gateway the standard factory builds")]
    public Task ReadThroughTheStandardGateway() => Read<DataGatewayFactory>();

    [When("the data set is read through a gateway the ETL factory builds")]
    public Task ReadThroughTheEtlGateway() => Read<EtlDataGatewayFactory>();

    [Then("the read answers {int} rows")]
    public void Answers(int rows)
    {
        var read = _read.ShouldNotBeNull();
        read.HasSucceeded(out var readValue).ShouldBeTrue(read.CurrentMessage);
        readValue.ShouldNotBeNull().Count().ShouldBe(rows);
    }

    // The strategy a read ran under is stated by the gateway's own coded line of the options it resolved.
    [Then("the read ran under the strategy {string}")]
    public void RanUnder(string strategy)
        => _log.Lines.ShouldContain(line => line.Contains($"Data set '{DataSet}' reads under strategy '{strategy}'", StringComparison.Ordinal));

    private async Task Read<TFactory>()
        where TFactory : class, IDataGatewayFactory
    {
        var host = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings());
        foreach (var (key, value) in _stated)
            host.Configuration[key] = value;
        var settings = FederationSettingsConfiguration.Read(host, NullLogger<FederatedReadThroughAGatewaySteps>.Instance);
        settings.HasSucceeded(out var settingsValue).ShouldBeTrue(settings.CurrentMessage);

        var dataSets = new Mock<IDataSetConfigurationProvider>();
        dataSets.Setup(p => p.Get(DataSet, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataSetImplementationConfiguration>.Succeeded(_dataSet.ShouldNotBeNull()));

        var services = new ServiceCollection();
        services.AddSingleton<ILoggerFactory>(_log);
        services.AddSingleton(_connections.Object);
        services.AddSingleton(Mock.Of<IPlatformConnectionProvider>());
        services.AddSingleton(_stores.Object);
        services.AddSingleton(dataSets.OwnedBy(PlatformTenants.GlobalTenant).Object);
        services.AddSingleton(Mock.Of<IDomainConfigurationProvider<IDataStoreImplementationConfiguration>>());
        services.AddSingleton(Mock.Of<IConnectionLimitResolver>());
        services.AddSingleton(new ConnectionLimitCounterStore());
        services.AddSingleton(Transformations());
        services.AddSingleton(FederatedDataSetTypeTests.Joins(ignoresCase: true));
        services.AddSingleton(settingsValue.ShouldNotBeNull());
        services.AddSingleton<IDataGatewayFactory, TFactory>();
        await using var provider = services.BuildServiceProvider();

        _read = await provider.GetRequiredService<IDataGatewayFactory>().Create((IGenericConfiguration)new MainDataGatewayConfiguration
            {
                Id = Guid.CreateVersion7(),
                Name = "Main",
                Domain = "DataGateway",
                Implementation = "Main",
                IsEnabled = true,
            }).ShouldHaveSucceeded().ShouldBeAssignableTo<IDataGateway>().ShouldNotBeNull()
            .Execute<IEnumerable<DataRecord>>(new QueryCommand<DataRecord>(), new DataSetTarget(DataSet), TestContext.Current.CancellationToken);
    }

    // A source in its own data store, over its own connection, whose records carry the store's column name.
    private DataSetSourceConfiguration Source(string name, string store, string container, int rows)
    {
        var connectionId = Guid.CreateVersion7();
        var found = new Mock<IDataContainer> { DefaultValue = DefaultValue.Mock };
        found.Setup(c => c.Parent.Store.ConnectionId).Returns(connectionId);
        _stores.Setup(s => s.Get(store, "dbo", container, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataContainer>.Succeeded(found.Object));
        // Why a None: a source store is a user store, which no host declares. 1.x's loose mock answered null for it; a loose mock of a union
        // answers a default, which holds no case (FDW-8212).
        _stores.Setup(s => s.GetReference(store, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<DataStoreReference>.NoValue());

        var connection = new Mock<IDataConnection>();
        connection.As<IRecordSourceConnection>()
            .Setup(c => c.OpenRecordSource(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Result<IRecordSource<DataRecord>>.Succeeded(new FederatedDataSetTypeTests.Records(
                FederatedDataSetTypeTests.Schema("label"), [.. Enumerable.Range(1, rows).Select(_ => new object?[] { name })])));
        _connections.Setup(c => c.Get(connectionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataConnection>.Succeeded(connection.Object));

        var source = FederatedDataSetTypeTests.Source(name, container, ("Name", "label"));
        source.DataStoreName = store;
        return source;
    }

    // No mapping has a transformation attached: the resolver reads the attachments and finds none.
    private FieldMappingTransformationResolver Transformations()
    {
        var gateway = new Mock<IConfigurationGateway>();
        gateway.Setup(g => g.Execute<IEnumerable<FieldMappingTransformationConfiguration>>(
                It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IEnumerable<FieldMappingTransformationConfiguration>>.Succeeded([]));
        var gateways = new Mock<IConfigurationGatewayProvider>();
        gateways.Setup(g => g.Get(It.IsAny<string>())).Returns(Result<IConfigurationGateway>.Succeeded(gateway.Object));
        return new FieldMappingTransformationResolver(
            gateways.Object,
            new TransformationConfigurationProvider(
                _log.CreateLogger<TransformationConfigurationProvider>(), gateways.Object, "PlatformConfiguration", "transform", "Transformation",
                TransformationDescriptionDoubles.Writer(), TransformationDescriptionDoubles.Queries(), Mock.Of<Fdw.Services.Configuration.IRunContentSaveGate>(gate => gate.Admits(It.IsAny<Fdw.Services.Configuration.RunContentChange>(), It.IsAny<System.Threading.CancellationToken>()) == System.Threading.Tasks.Task.FromResult(Fdw.Results.Result.Succeeded()))));
    }
}
