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
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.TestDouble;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Configuration;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// The containers a command names are built once for a caller and kept while nothing the build read is written (FDW-4328), so a run of commands on one
/// store does not build the store again for each.
/// </summary>
[Trait("Category", "Caching")]
public sealed class KeptContainerSliceTests
{
    private const string Connection = "PlatformConfiguration";
    private const string Store = "ChatOpsDb";
    private static readonly DataStoreTarget StoreRows = new(Connection, "data", "DataStore");

    [Fact]
    [Trait("Priority", "P1")]
    public async Task ContainersOfOneStoreAreBuiltOnceForACallerAcrossCommands()
    {
        _ = PlatformConnection.Declare(Connection);
        var fixture = new Fixture();
        var provider = fixture.Provider();

        for (var command = 0; command < 5; command++)
        {
            var container = await provider.Get(Store, "chat", "Message", TestContext.Current.CancellationToken);
            container.IsSuccess.ShouldBeTrue(container.CurrentMessage);
        }

        fixture.Builds.ShouldBe(1);
    }

    private sealed class Fixture : IImplementationServiceProvider<IGenericConnection, IConnectionImplementationConfiguration>
    {
        private readonly Mock<IDataConnection> _connection = new();
        private readonly ConfigurationGateway _gateway;

        public Fixture()
        {
            _connection
                .Setup(c => c.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(GenericResult<IEnumerable<Dictionary<string, object?>>>.Success(
                    [new Dictionary<string, object?>(StringComparer.Ordinal) { ["Name"] = Store }]));

            var caller = new Mock<IAuthenticationContext>();
            caller.SetupGet(c => c.IsAuthenticated).Returns(true);
            caller.SetupGet(c => c.UserId).Returns(Guid.NewGuid().ToString());
            var accessor = new Mock<IAuthenticationContextAccessor>();
            accessor.SetupGet(a => a.Current).Returns(caller.Object);

            _gateway = new ConfigurationGateway(
                Connection,
                this,
                new ConfigurationSchema { Connections = [new MockConnectionConfiguration { Name = Connection, Implementation = MockConnectionType.OptionName }] },
                NullLogger<ConfigurationGateway>.Instance,
                new DataGatewayResultCache(new MemoryCache(new MemoryCacheOptions()), loggerFactory: null),
                new MainDataGatewayConfiguration { IsEnabled = true, EnableCache = true },
                accessor.Object,
                publisher: null,
                () => true,
                builtTree: [Tree(Connection, "data", "DataStore")]);
        }

        public int Builds { get; private set; }

        public ConfigurationGatewayDataStoreProvider Provider()
        {
            var configuration = new Mock<IDomainConfigurationProvider<IDataStoreImplementationConfiguration>>();
            configuration
                .Setup(p => p.Get(Store, It.IsAny<int>(), It.IsAny<ChildNarrowing>(), ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
                .Returns(async () =>
                {
                    var read = await _gateway.Execute<IEnumerable<Dictionary<string, object?>>>(
                        new QueryCommand<Dictionary<string, object?>>(), StoreRows, TestContext.Current.CancellationToken);
                    read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
                    return GenericResult<IDataStoreImplementationConfiguration>.Success(new DataStoreImplementationConfiguration
                    {
                        Name = Store,
                        ConnectionId = Guid.NewGuid(),
                        Paths = [new DataPathConfiguration { Name = "chat", Containers = [new DataContainerConfiguration { Name = "Message" }] }],
                    });
                });
            configuration
                .Setup(p => p.Get(ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
                .ReturnsAsync(GenericResult<IReadOnlyList<IDataStoreImplementationConfiguration>>.Success([]));

            var builder = new Mock<IDataStoreBuilder>();
            builder.Setup(b => b.Configure(It.IsAny<IGenericConfiguration>())).Returns(GenericResult.Success());
            builder.Setup(b => b.Build(It.IsAny<CancellationToken>())).ReturnsAsync(() =>
            {
                Builds++;
                return GenericResult<IDataStore>.Success(Tree(Store, "chat", "Message"));
            });
            var selector = new Mock<IDataStoreBuilderSelector>();
            selector.Setup(s => s.Select(It.IsAny<IDataStoreImplementationConfiguration>(), It.IsAny<ILogger?>()))
                .Returns(GenericResult<IDataStoreBuilder>.Success(builder.Object));

            var gateways = new Mock<IConfigurationGatewayProvider>();
            gateways.Setup(g => g.Get(It.IsAny<string>())).Returns(GenericResult<IConfigurationGateway>.Success(_gateway));

            return new ConfigurationGatewayDataStoreProvider(
                NullLogger<ConfigurationGatewayDataStoreProvider>.Instance,
                new ConfiguredDataStoreProvider(NullLogger<ConfiguredDataStoreProvider>.Instance, configuration.Object, selector.Object),
                configuration.Object,
                gateways.Object);
        }

        public Task<IGenericResult<IGenericConnection>> Create(IConnectionImplementationConfiguration configuration, CancellationToken cancellationToken = default)
            => Task.FromResult<IGenericResult<IGenericConnection>>(GenericResult<IGenericConnection>.Success(_connection.Object));

        public Task<IGenericResult<Fdw.Abstractions.IGenericService>> Create(IImplementationConfiguration configuration, CancellationToken cancellationToken = default)
            => Task.FromResult<IGenericResult<Fdw.Abstractions.IGenericService>>(GenericResult<Fdw.Abstractions.IGenericService>.Success(_connection.Object));

        private static IDataStore Tree(string storeName, string pathName, string containerName)
        {
            var container = new Mock<IDataContainer>();
            var path = new Mock<IDataNodePath>();
            var store = new Mock<IDataStore>();

            container.SetupGet(c => c.Name).Returns(containerName);
            container.SetupGet(c => c.Parent).Returns(path.Object);
            path.SetupGet(p => p.Name).Returns(pathName);
            path.SetupGet(p => p.Containers).Returns([container.Object]);
            path.Setup(p => p.Container(containerName)).Returns(GenericResult<IDataContainer>.Success(container.Object));
            store.SetupGet(s => s.Name).Returns(storeName);
            store.SetupGet(s => s.Paths).Returns([path.Object]);
            store.Setup(s => s.Path(pathName)).Returns(GenericResult<IDataNodePath>.Success(path.Object));
            return store.Object;
        }
    }
}
