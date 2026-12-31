using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Configuration;
using Fdw.Data.Abstractions;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.TestDouble;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Configuration;
using Fdw.Services.Data.Etl;
using Fdw.Services.Data.Limits;
using Fdw.Services.Data.Transformations;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Fdw.Services.Data.Tests;

/// <summary>Doubles for a store the host declares: its connection, its tree, its configuration gateway with the cache on, and the data gateways over it.</summary>
internal static class DeclaredStoreDoubles
{
    /// <summary>A caller: the system context, or a signed-in person.</summary>
    public static IAuthenticationContextAccessor Caller(bool system)
    {
        var person = new Mock<IAuthenticationContext>();
        person.SetupGet(c => c.IsAuthenticated).Returns(true);
        person.SetupGet(c => c.UserId).Returns("0193a4f1-7c2e-7b10-9a33-5f0e2b9c4d18");
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupGet(a => a.Current).Returns(system ? new SystemAuthenticationContext() : person.Object);
        return accessor.Object;
    }

    /// <summary>A declared store that holds the containers of <paramref name="targets"/>, all in one path.</summary>
    public static IDataStore Tree(params DataStoreTarget[] targets)
    {
        var path = new Mock<IDataNodePath>();
        path.SetupGet(p => p.Name).Returns(targets[0].Path!);
        path.SetupGet(p => p.Containers).Returns([.. targets.Select(target =>
        {
            var container = new Mock<IDataContainer>();
            container.SetupGet(c => c.Name).Returns(target.Container);
            container.SetupGet(c => c.Schema).Returns(new ContainerSchema { Fields = [] });
            container.SetupGet(c => c.Parent).Returns(path.Object);
            path.Setup(p => p.Container(target.Container)).Returns(Result<IDataContainer>.Succeeded(container.Object));
            return container.Object;
        })]);

        var store = new Mock<IDataStore>();
        store.SetupGet(s => s.Name).Returns(targets[0].DataStore);
        store.SetupGet(s => s.Paths).Returns([path.Object]);
        store.Setup(s => s.Path(targets[0].Path!)).Returns(Result<IDataNodePath>.Succeeded(path.Object));
        return store.Object;
    }

    /// <summary>The configuration gateway of the connection <paramref name="name"/>, which keeps the reads it makes.</summary>
    public static ConfigurationGateway ConfigurationGateway(string name, OneConnection connection, IAuthenticationContextAccessor caller, params IDataStore[] tree)
        => new(
            name,
            connection,
            new ConfigurationSchema { Connections = [new MockConnectionConfiguration { Name = name, Implementation = MockConnectionType.OptionName }] },
            NullLogger<ConfigurationGateway>.Instance,
            new DataGatewayResultCache(new MemoryCache(new MemoryCacheOptions()), loggerFactory: null),
            new MainDataGatewayConfiguration { IsEnabled = true, EnableCache = true },
            caller,
            publisher: null,
            () => true,
            builtTree: tree);

    /// <summary>The main data gateway, or the ETL one.</summary>
    public static IDataGateway DataGateway(
        bool etl, IDataConnectionProvider connections, IDataStoreProvider stores, IConfigurationGatewayProvider gateways, IAuthenticationContextAccessor caller,
        IPlatformConnectionProvider platformConnections)
    {
        var dataSets = new Mock<IDataSetConfigurationProvider>().Object;
        var storeRows = new Mock<IDomainConfigurationProvider<IDataStoreImplementationConfiguration>>().Object;
        var limits = new Mock<IConnectionLimitResolver>().Object;
        var transformations = new FieldMappingTransformationResolver(
            gateways,
            new TransformationConfigurationProvider(
                NullLogger<TransformationConfigurationProvider>.Instance, gateways, "PlatformConfiguration", "transform", "Transformation",
                TransformationDescriptionDoubles.Writer(), TransformationDescriptionDoubles.Queries(), Mock.Of<Fdw.Services.Configuration.IRunContentSaveGate>(gate => gate.Admits(It.IsAny<Fdw.Services.Configuration.RunContentChange>(), It.IsAny<System.Threading.CancellationToken>()) == System.Threading.Tasks.Task.FromResult(Fdw.Results.Result.Succeeded()))));

        return etl
            ? new EtlDataGateway(
                NullLoggerFactory.Instance, connections, platformConnections, dataSets, storeRows, limits, new ConnectionLimitCounterStore(), transformations,
                dataStoreProvider: stores, authenticationContextAccessor: caller, configurationGateways: gateways)
            : new DataGatewayService(
                NullLoggerFactory.Instance, connections, platformConnections, dataSets, storeRows, limits, new ConnectionLimitCounterStore(), transformations,
                dataStoreProvider: stores, authenticationContextAccessor: caller, configurationGateways: gateways);
    }

    /// <summary>The framework's gateway provider over <paramref name="gateway"/>, which is what the host's services ask by name.</summary>
    public static IDataGatewayProvider Provider(IDataGateway gateway)
    {
        var factory = new Mock<IDataGatewayFactory>();
        factory.Setup(f => f.Create<IDataGateway>(It.IsAny<IGenericConfiguration>())).Returns(Result<IDataGateway>.Succeeded(gateway));
        return new MainDataGatewayProvider(factory.Object, new MainDataGatewayConfiguration());
    }

    /// <summary>The connection a configuration gateway opens, and how many times it was asked for.</summary>
    internal sealed class OneConnection(IDataConnection connection) : IImplementationServiceProvider<IGenericConnection, IConnectionImplementationConfiguration>
    {
        /// <summary>Gets how many times the connection was asked for.</summary>
        public int Opened { get; private set; }

        /// <inheritdoc />
        public Task<Result<IGenericConnection>> Create(IConnectionImplementationConfiguration configuration, CancellationToken cancellationToken = default)
        {
            Opened++;
            return Task.FromResult<Result<IGenericConnection>>(Result<IGenericConnection>.Succeeded(connection));
        }

        /// <inheritdoc />
        public Task<Result<Fdw.Abstractions.IGenericService>> Create(IImplementationConfiguration configuration, CancellationToken cancellationToken = default)
            => Task.FromResult<Result<Fdw.Abstractions.IGenericService>>(Result<Fdw.Abstractions.IGenericService>.Succeeded(connection));
    }
}
