using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Configuration;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Messages;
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
/// The load of all stores is built once for a caller and shared, and no request is answered with a model from before a change made before it (FDW-10477).
/// </summary>
[Trait("Category", "Caching")]
public sealed class SharedDataStoreLoadTests
{
    private const string Connection = "PlatformConfiguration";
    private const string Store = "ChatOpsDb";
    private const string BrokenStore = "BrokenDb";
    private const int Requests = 12;
    private static readonly DataStoreTarget StoreRows = new(Connection, "data", "DataStore");

    [Fact]
    [Trait("Priority", "P1")]
    public async Task ManyRequestsForAllStoresRunOneBuild()
    {
        _ = PlatformConnection.Declare(Connection);
        var fixture = new Fixture(cacheEnabled: true);
        var provider = fixture.Provider();

        var requests = Enumerable.Range(0, Requests).Select(_ => provider.Get(TestContext.Current.CancellationToken)).ToArray();
        fixture.Release.SetResult();
        var answers = await Task.WhenAll(requests);

        answers.ShouldAllBe(answer => answer.IsSuccess);
        fixture.Builds.ShouldBe(1);
    }

    // FDW-10708: the gateway's own stores cannot be ruled out, so the store is not looked for elsewhere.
    [Fact]
    [Trait("Priority", "P1")]
    public async Task AGatewayThatCannotBeHadFailsTheReadOfAStoreWithItsOwnMessage()
    {
        _ = PlatformConnection.Declare(Connection);
        var fixture = new Fixture(cacheEnabled: true) { GatewayFailure = Failure.From(new GenericMessage("no gateway")) };
        var provider = fixture.Provider();

        var store = await provider.Get(Store, TestContext.Current.CancellationToken);
        var reference = await provider.GetReference(Store, TestContext.Current.CancellationToken);

        store.IsFailure.ShouldBeTrue();
        store.Messages.Select(message => message.Message).ShouldContain("no gateway");
        reference.IsFailure.ShouldBeTrue();
        reference.Messages.Select(message => message.Message).ShouldContain("no gateway");
        fixture.Builds.ShouldBe(0);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task WithTheResultCacheOffEveryRequestBuilds()
    {
        _ = PlatformConnection.Declare(Connection);
        var fixture = new Fixture(cacheEnabled: false);
        var provider = fixture.Provider();

        var requests = Enumerable.Range(0, Requests).Select(_ => provider.Get(TestContext.Current.CancellationToken)).ToArray();
        fixture.Release.SetResult();
        _ = await Task.WhenAll(requests);

        fixture.Builds.ShouldBe(Requests);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, Requests)]
    [Trait("Priority", "P1")]
    public async Task ManyRequestsForOneStoreShareItsBuildOnlyWithTheResultCacheOn(bool cacheEnabled, int builds)
    {
        _ = PlatformConnection.Declare(Connection);
        var fixture = new Fixture(cacheEnabled);
        var provider = fixture.Provider();

        var requests = Enumerable.Range(0, Requests).Select(_ => provider.Get(Store, TestContext.Current.CancellationToken)).ToArray();
        fixture.Release.SetResult();
        _ = await Task.WhenAll(requests);

        fixture.Builds.ShouldBe(builds);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TwoPeopleBuildTheirOwnStoresWhereTheConnectionTellsThemApart()
    {
        _ = PlatformConnection.Declare(Connection);
        var fixture = new Fixture(cacheEnabled: true, implementation: ProbeSessionContextConnectionType.OptionName);
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        fixture.Sees(first, "FirstDb");
        fixture.Sees(second, "SecondDb");
        var provider = fixture.Provider();

        // Both builds are held, so the second person asks while the first person's build is in flight.
        fixture.ActAs(first);
        var firstAsks = provider.Get(TestContext.Current.CancellationToken);
        fixture.ActAs(second);
        var secondAsks = provider.Get(TestContext.Current.CancellationToken);
        fixture.Release.SetResult();
        var firstSees = await firstAsks;
        var secondSees = await secondAsks;

        // Each list holds the caller's own store and the store the host's schema declares.
        var firstNames = firstSees.ShouldHaveSucceeded().ShouldNotBeNull().Select(store => store.Name).ToArray();
        firstNames.ShouldBe(["FirstDb", Connection]);
        firstNames.ShouldNotContain("SecondDb");
        var secondNames = secondSees.ShouldHaveSucceeded().ShouldNotBeNull().Select(store => store.Name).ToArray();
        secondNames.ShouldBe(["SecondDb", Connection]);
        secondNames.ShouldNotContain("FirstDb");
        fixture.Builds.ShouldBe(2);

        // And each is answered from their own kept list.
        fixture.ActAs(first);
        var again = await provider.Get(TestContext.Current.CancellationToken);

        var againNames = again.ShouldHaveSucceeded().ShouldNotBeNull().Select(store => store.Name).ToArray();
        againNames.ShouldBe(["FirstDb", Connection]);
        againNames.ShouldNotContain("SecondDb");
        fixture.Builds.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task PeopleOfOneTenantShareTheBuildWhereTheConnectionDoesNotTellThemApart()
    {
        _ = PlatformConnection.Declare(Connection);
        var fixture = new Fixture(cacheEnabled: true);
        var provider = fixture.Provider();
        fixture.Release.SetResult();

        _ = await provider.Get(TestContext.Current.CancellationToken);
        fixture.ActAs(Guid.NewGuid());
        _ = await provider.Get(TestContext.Current.CancellationToken);

        // A connection with no session context answers every person of a tenant with the same rows.
        fixture.Builds.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ARequestAfterAChangeDoesNotTakeTheBuildThatBeganBeforeIt()
    {
        _ = PlatformConnection.Declare(Connection);
        var fixture = new Fixture(cacheEnabled: true);
        var provider = fixture.Provider();

        var before = provider.Get(TestContext.Current.CancellationToken);
        await fixture.Read.Task;
        fixture.Change();
        var after = provider.Get(TestContext.Current.CancellationToken);
        fixture.Release.SetResult();
        _ = await Task.WhenAll(before, after);

        fixture.Builds.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task ALoadThatLeftAStoreOutIsKeptUntilAWrite()
    {
        _ = PlatformConnection.Declare(Connection);
        var fixture = new Fixture(cacheEnabled: true, withAStoreThatCannotBeBuilt: true);
        var provider = fixture.Provider();
        fixture.Release.SetResult();

        var first = await provider.Get(TestContext.Current.CancellationToken);
        var second = await provider.Get(TestContext.Current.CancellationToken);

        first.IsSuccess.ShouldBeTrue(first.CurrentMessage);
        second.ShouldHaveSucceeded().ShouldNotBeNull().ShouldNotContain(store => store.Name == BrokenStore);
        fixture.Builds.ShouldBe(1);

        // What leaves a store out is its stored configuration, so a write of it is what has to build again.
        fixture.Change();
        _ = await provider.Get(TestContext.Current.CancellationToken);

        fixture.Builds.ShouldBe(2);
    }

    [Fact]
    [Trait("Priority", "P1")]
    public async Task ACallerThatComesRoundAfterABuildWasKeptTakesItAndDoesNotBuild()
    {
        _ = PlatformConnection.Declare(Connection);
        var joined = () => { };
        var fixture = new Fixture(cacheEnabled: true, loggerFactory: new JoinHookLoggerFactory(() => joined()));

        // Off the test's synchronization context, so that ending the first build runs it to its end on this thread.
        await Task.Run(async () =>
        {
            var fail = new TaskCompletionSource();
            var builds = 0;
            Task<Result<string>>? other = null;
            var otherEnded = false;

            async Task<Result<string>> Failing()
            {
                await fixture.ReadStoreRows().ConfigureAwait(false);
                await fail.Task.ConfigureAwait(false);
                return Failure.From(new GenericMessage("the first build broke"));
            }

            async Task<Result<string>> Building()
            {
                _ = Interlocked.Increment(ref builds);
                await fixture.ReadStoreRows().ConfigureAwait(false);
                return Result<string>.Succeeded("built");
            }

            var first = fixture.Gateway.Derive("model", Failing, _ => true, CancellationToken.None);

            // As the second caller joins the first build and before it waits: that build ends, and a third caller builds and keeps the value.
            joined = () =>
            {
                joined = () => { };
                fail.SetResult();
                other = fixture.Gateway.Derive("model", Building, _ => true, CancellationToken.None);
                otherEnded = other.IsCompleted;
            };
            var late = await fixture.Gateway.Derive("model", Building, _ => true, CancellationToken.None).ConfigureAwait(false);

            otherEnded.ShouldBeTrue();
            (await first.ConfigureAwait(false)).IsSuccess.ShouldBeFalse();
            late.ShouldHaveSucceeded().ShouldBe("built");
            builds.ShouldBe(1);
        }, TestContext.Current.CancellationToken);
    }

    private sealed class Fixture : IImplementationServiceProvider<IGenericConnection, IConnectionImplementationConfiguration>
    {
        private readonly Mock<IDataConnection> _connection = new();
        private readonly Mock<IAuthenticationContext> _caller = new();
        private readonly ConfigurationGateway _gateway;
        private readonly bool _withAStoreThatCannotBeBuilt;
        private readonly Dictionary<Guid, string> _seen = [];
        private Guid _person;
        private int _builds;

        public Fixture(bool cacheEnabled, bool withAStoreThatCannotBeBuilt = false, string implementation = MockConnectionType.OptionName, ILoggerFactory? loggerFactory = null)
        {
            _withAStoreThatCannotBeBuilt = withAStoreThatCannotBeBuilt;
            _connection
                .Setup(c => c.Execute<IEnumerable<Dictionary<string, object?>>>(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<IEnumerable<Dictionary<string, object?>>>.Succeeded(
                    [new Dictionary<string, object?>(StringComparer.Ordinal) { ["Name"] = Store }]));

            _caller.SetupGet(c => c.IsAuthenticated).Returns(true);
            ActAs(Guid.NewGuid());
            var accessor = new Mock<IAuthenticationContextAccessor>();
            accessor.SetupGet(a => a.Current).Returns(_caller.Object);

            _gateway = new ConfigurationGateway(
                Connection,
                this,
                new ConfigurationSchema { Connections = [new MockConnectionConfiguration { Name = Connection, Implementation = implementation }] },
                NullLogger<ConfigurationGateway>.Instance,
                new DataGatewayResultCache(new MemoryCache(new MemoryCacheOptions()), loggerFactory),
                new MainDataGatewayConfiguration { IsEnabled = true, EnableCache = cacheEnabled },
                accessor.Object,
                publisher: null,
                () => true,
                builtTree: [Tree(Connection, "data", "DataStore")]);
        }

        // Completed by the test: the builds wait on it, so they overlap.
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        // Completed when a build has made its first read.
        public TaskCompletionSource Read { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int Builds => _builds;

        public ConfigurationGateway Gateway => _gateway;

        public Failure? GatewayFailure { get; init; }

        public void ActAs(Guid person)
        {
            _person = person;
            _caller.SetupGet(c => c.UserId).Returns(person.ToString());
        }

        // The one store this person's read of the store rows returns, as row security would.
        public void Sees(Guid person, string storeName) => _seen[person] = storeName;

        public void Change() => _gateway.InvalidateCachedResults(StoreRows);

        public ConfigurationGatewayDataStoreProvider Provider()
        {
            var broken = new DataStoreImplementationConfiguration { Id = Guid.NewGuid(), Name = BrokenStore };
            var configuration = new Mock<IDomainConfigurationProvider<IDataStoreImplementationConfiguration>>();
            var names = new ConcurrentDictionary<Guid, string>();
            configuration
                .Setup(p => p.Get(It.IsAny<CancellationToken>()))
                .Returns(async () =>
                {
                    // Taken before the read, as the caller of this call.
                    var row = Row(_seen.TryGetValue(_person, out var own) ? own : Store);
                    names[row.Id] = row.Name;
                    await ReadStoreRows();
                    return Result<IReadOnlyList<IDataStoreImplementationConfiguration>>.Succeeded(
                        _withAStoreThatCannotBeBuilt ? [row, broken] : [row]);
                });
            configuration
                .Setup(p => p.Get(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Returns(async (string name, CancellationToken _) =>
                {
                    await ReadStoreRows();
                    return Result<IDataStoreImplementationConfiguration>.Succeeded(Row(name));
                });

            // The load of all stores reads each listed row again by its Id.
            configuration
                .Setup(p => p.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
                .Returns(async (Guid id, CancellationToken _) =>
                {
                    await ReadStoreRows();
                    return Result<IDataStoreImplementationConfiguration>.Succeeded(Row(names[id]));
                });

            configuration
                .Setup(p => p.Get(broken.Id, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<IDataStoreImplementationConfiguration>.Succeeded(broken));

            var selector = new Mock<IDataStoreBuilderSelector>();
            selector.Setup(s => s.Select(It.IsAny<IDataStoreImplementationConfiguration>(), It.IsAny<ILogger?>()))
                .Returns((IDataStoreImplementationConfiguration cfg, ILogger? _) => Result<IDataStoreBuilder>.Succeeded(BuilderOf(cfg.Name)));
            selector.Setup(s => s.Select(broken, It.IsAny<ILogger?>()))
                .Returns(Failure.From(new GenericMessage("the stored configuration cannot be built")));

            var gateways = new Mock<IConfigurationGatewayProvider>();
            gateways.Setup(g => g.Get(It.IsAny<string>()))
                .Returns(GatewayFailure is { } failure ? (Result<IConfigurationGateway>)failure : Result<IConfigurationGateway>.Succeeded(_gateway));

            return new ConfigurationGatewayDataStoreProvider(
                NullLogger<ConfigurationGatewayDataStoreProvider>.Instance,
                new ConfiguredDataStoreProvider(NullLogger<ConfiguredDataStoreProvider>.Instance, configuration.Object, selector.Object),
                configuration.Object,
                gateways.Object);
        }

        private static DataStoreImplementationConfiguration Row(string name) => new()
        {
            Id = Guid.NewGuid(), Name = name,
            Paths = [new DataPathConfiguration { Name = "chat", PathValue = "chat", Containers = [new DataContainerConfiguration { Name = "Message" }] }],
        };

        private IDataStoreBuilder BuilderOf(string storeName)
        {
            var builder = new Mock<IDataStoreBuilder>();
            builder.Setup(b => b.Configure(It.IsAny<IGenericConfiguration>())).Returns(Result.Succeeded());
            builder.Setup(b => b.Build(It.IsAny<CancellationToken>())).Returns(async () =>
            {
                _ = Interlocked.Increment(ref _builds);
                await Release.Task;
                return Result<IDataStore>.Succeeded(Tree(storeName, "chat", "Message"));
            });
            return builder.Object;
        }

        public async Task ReadStoreRows()
        {
            var read = await _gateway.Execute<IEnumerable<Dictionary<string, object?>>>(
                new QueryCommand<Dictionary<string, object?>>(), StoreRows, TestContext.Current.CancellationToken);
            read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
            _ = Read.TrySetResult();
        }

        public Task<Result<IGenericConnection>> Create(IConnectionImplementationConfiguration configuration, CancellationToken cancellationToken = default)
            => Task.FromResult(Result<IGenericConnection>.Succeeded(_connection.Object));

        public Task<Result<Fdw.Abstractions.IGenericService>> Create(IImplementationConfiguration configuration, CancellationToken cancellationToken = default)
            => Task.FromResult(Result<Fdw.Abstractions.IGenericService>.Succeeded(_connection.Object));

        private static IDataStore Tree(string storeName, string pathName, string containerName)
        {
            var container = new Mock<IDataContainer>();
            var path = new Mock<IDataNodePath>();
            var store = new Mock<IDataStore>();

            container.SetupGet(c => c.Name).Returns(containerName);
            container.SetupGet(c => c.Parent).Returns(path.Object);
            path.SetupGet(p => p.Name).Returns(pathName);
            path.SetupGet(p => p.Containers).Returns([container.Object]);
            path.Setup(p => p.Container(containerName)).Returns(Result<IDataContainer>.Succeeded(container.Object));
            store.SetupGet(s => s.Name).Returns(storeName);
            store.SetupGet(s => s.Paths).Returns([path.Object]);
            store.Setup(s => s.Path(pathName)).Returns(Result<IDataNodePath>.Succeeded(path.Object));
            return store.Object;
        }
    }
}
