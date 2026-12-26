using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Commands.Data.Abstractions.Caching;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Results;
using Moq;
using Shouldly;
using Xunit;

namespace Fdw.Services.Data.Tests;

/// <summary>
/// Transactions on a store the host declares (FDW-10424): the system context's runs on the store's configuration gateway, anyone else is refused before a
/// connection is opened, a stored connection is reached as before, and one transaction writes one store only. Both data gateways follow the same rule.
/// </summary>
public sealed class DeclaredStoreTransactionTests
{
    private const string Declared = "PlatformConfiguration";
    private const string Stored = "Warehouse";
    private static readonly DataStoreTarget Rows = new(Declared, "chat", "Message");
    private static readonly DataStoreTarget OtherStoreRows = new("AuthDb", "auth", "Session");

    private readonly List<string> _calls = [];
    private readonly Mock<IDataConnection> _connection = new();
    private readonly DeclaredStoreDoubles.OneConnection _declaredConnection;
    private readonly Mock<IDataConnectionProvider> _connections = new();
    private readonly Mock<IPlatformConnectionProvider> _platformConnections = new();
    private readonly Mock<IDataStoreProvider> _stores = new();
    private readonly Mock<IConfigurationGatewayProvider> _gateways = new();
    private int _reads;

    public DeclaredStoreTransactionTests()
    {
        var unit = new Mock<IDataConnectionTransaction>();
        unit.Setup(u => u.Execute<int>(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IDataCommand _, IDataContainer container, CancellationToken _) => Called($"write {container.Name}", GenericResult<int>.Success(1)));
        unit.Setup(u => u.Commit(It.IsAny<CancellationToken>())).ReturnsAsync(() => Called("commit", GenericResult.Success()));
        unit.Setup(u => u.Rollback(It.IsAny<CancellationToken>())).ReturnsAsync(() => Called("rollback", GenericResult.Success()));
        _connection.As<ITransactionalDataConnection>()
            .Setup(c => c.BeginTransaction(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => Called("begin", GenericResult<IDataConnectionTransaction>.Success(unit.Object)));
        _connection
            .Setup(c => c.Execute<IEnumerable<string>>(It.IsAny<IDataCommand>(), It.IsAny<IDataContainer>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<IEnumerable<string>>.Success([$"read {++_reads}"]));
        _declaredConnection = new DeclaredStoreDoubles.OneConnection(_connection.Object);

        _stores.Setup(p => p.GetReference(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string name, CancellationToken _) => GenericResult<DataStoreReference>.Success(
                new DataStoreReference(name, Guid.NewGuid(), !string.Equals(name, Stored, StringComparison.Ordinal))));
        _connections.Setup(p => p.Get<IDataConnection>(Stored, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<IDataConnection>.Success(_connection.Object));
        _platformConnections.Setup(p => p.Get(Stored, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => GenericResult<IDataConnection>.Success(_connection.Object));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task TheSystemContextCommitsOnADeclaredStore(bool etl)
    {
        await using (var unit = await Begin(DataGateway(etl, system: true), Declared))
        {
            (await unit.Execute<int>(Write(), Rows, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
            (await unit.Commit(TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
        }

        _calls.ShouldBe(["begin", "write Message", "commit"]);
        _connections.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task TheSystemContextRollsBackOnADeclaredStore(bool etl)
    {
        await using (var unit = await Begin(DataGateway(etl, system: true), Declared))
        {
            (await unit.Execute<int>(Write(), Rows, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
            (await unit.Rollback(TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
        }

        _calls.ShouldBe(["begin", "write Message", "rollback"]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task APersonIsRefusedOnADeclaredStoreAndNoConnectionIsOpened(bool etl)
    {
        var begun = await DataGateway(etl, system: false).BeginTransaction(Declared, TestContext.Current.CancellationToken);

        begun.IsFailure.ShouldBeTrue();
        begun.Code.ShouldBeSameAs(DataServiceResultCodes.ByName("HostDeclaredStoreRefused"));
        _calls.ShouldBeEmpty();
        _declaredConnection.Opened.ShouldBe(0);
        _gateways.Verify(g => g.Get(It.IsAny<string>()), Times.Never);
        _connections.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task APersonIsServedOnADeclaredStoreThroughTheGatewayOfTheHostsServicesOnly(bool etl)
    {
        var main = DataGateway(etl, system: false);
        var gateway = DeclaredStoreDoubles.Provider(main).ByName(DataGatewayNames.HostServices);

        await using (var unit = await Begin(gateway, Declared))
        {
            (await unit.Execute<int>(Write(), Rows, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
            (await unit.Commit(TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
        }

        (await Read(gateway)).ShouldBe("read 1");
        (await Read(gateway)).ShouldBe("read 2");
        var refused = await main.Execute<IEnumerable<string>>(new QueryCommand<string>(), Rows, TestContext.Current.CancellationToken);

        refused.Code.ShouldBeSameAs(DataServiceResultCodes.ByName("HostDeclaredStoreRefused"));
        _calls.ShouldBe(["begin", "write Message", "commit"]);
        _connections.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TheGatewayOfTheHostsServicesTakesAStoredConnectionFromThePlatformsProvider(bool etl)
    {
        await using (var unit = await Begin(DeclaredStoreDoubles.Provider(DataGateway(etl, system: false)).ByName(DataGatewayNames.HostServices), Stored))
            (await unit.Commit(TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

        _calls.ShouldBe(["begin", "commit"]);
        _platformConnections.Verify(p => p.Get(Stored, It.IsAny<CancellationToken>()), Times.Once);
        _connections.VerifyNoOtherCalls();
        _declaredConnection.Opened.ShouldBe(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AStoreLookupThatFailedRefusesTheTransaction(bool etl)
    {
        _stores.Setup(p => p.GetReference("Unreadable", It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<DataStoreReference>.Failure(new GenericMessage("the lookup of the store broke")));

        var begun = await DataGateway(etl, system: true).BeginTransaction("Unreadable", TestContext.Current.CancellationToken);

        begun.IsFailure.ShouldBeTrue();
        begun.Messages.ShouldContain(message => message.Message == "the lookup of the store broke");
        _connections.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AStoredConnectionIsReachedAsBefore(bool etl, bool system)
    {
        await using (var unit = await Begin(DataGateway(etl, system), Stored))
            (await unit.Commit(TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();

        _calls.ShouldBe(["begin", "commit"]);
        _platformConnections.VerifyNoOtherCalls();
        _connections.Verify(p => p.Get<IDataConnection>(Stored, It.IsAny<CancellationToken>()), Times.Once);
        _declaredConnection.Opened.ShouldBe(0);
    }

    // The gateway's tree holds both stores, so the command's container is found; only its store is wrong.
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ATransactionOnOneDeclaredStoreRefusesACommandForAnother()
    {
        await using var unit = await Begin(ConfigurationGateway(system: true), Declared);

        var written = await unit.Execute<int>(Write(), OtherStoreRows, TestContext.Current.CancellationToken);

        written.IsFailure.ShouldBeTrue();
        written.CurrentMessage.ShouldNotBeNull().ShouldContain(OtherStoreRows.DataStore);
        _calls.ShouldBe(["begin"]);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AConfigurationGatewayOpensATransactionOnItsOwnConnectionOnly()
    {
        var begun = await ConfigurationGateway(system: true).BeginTransaction(OtherStoreRows.DataStore, TestContext.Current.CancellationToken);

        begun.IsFailure.ShouldBeTrue();
        _declaredConnection.Opened.ShouldBe(0);
    }

    [Theory]
    [InlineData(true, "read 2")]
    [InlineData(false, "read 1")]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task ACommittedWriteDropsTheKeptReadsOfItsTableAndARollbackDoesNot(bool commits, string readAfter)
    {
        var gateway = ConfigurationGateway(system: true);
        (await Read(gateway)).ShouldBe("read 1");
        (await Read(gateway)).ShouldBe("read 1");

        await using (var unit = await Begin(gateway, Declared))
        {
            (await unit.Execute<int>(Write(), Rows, TestContext.Current.CancellationToken)).IsSuccess.ShouldBeTrue();
            var ended = commits
                ? await unit.Commit(TestContext.Current.CancellationToken)
                : await unit.Rollback(TestContext.Current.CancellationToken);
            ended.IsSuccess.ShouldBeTrue(ended.CurrentMessage);
        }

        (await Read(gateway)).ShouldBe(readAfter);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Caching")]
    public async Task ADataGatewayReadOfADeclaredStoreIsAnsweredFromTheCacheOnlyWhenTheCommandAsksForIt(bool etl)
    {
        var gateway = DataGateway(etl, system: true);

        (await Read(gateway)).ShouldBe("read 1");
        (await Read(gateway)).ShouldBe("read 2");
        (await Read(gateway, keeps: true)).ShouldBe("read 2");
        (await Read(gateway)).ShouldBe("read 3");
    }

    private static InsertCommand<object> Write() => new(new object());

    private static async Task<string> Read(IDataGateway gateway, bool keeps = false)
    {
        var query = keeps
            ? new QueryCommand<string> { Metadata = new Dictionary<string, object>(StringComparer.Ordinal) { [CachePolicy.CacheEnabledKey] = true } }
            : new QueryCommand<string>();
        var read = await gateway.Execute<IEnumerable<string>>(query, Rows, TestContext.Current.CancellationToken);
        read.IsSuccess.ShouldBeTrue(read.CurrentMessage);
        return read.Value!.Single();
    }

    private static async Task<IDataGatewayTransaction> Begin(IDataGateway gateway, string name)
    {
        var begun = await gateway.BeginTransaction(name, TestContext.Current.CancellationToken);
        begun.IsSuccess.ShouldBeTrue(begun.CurrentMessage);
        return begun.Value!;
    }

    private ConfigurationGateway ConfigurationGateway(bool system) => DeclaredStoreDoubles.ConfigurationGateway(
        Declared, _declaredConnection, DeclaredStoreDoubles.Caller(system), DeclaredStoreDoubles.Tree(Rows), DeclaredStoreDoubles.Tree(OtherStoreRows));

    private IDataGateway DataGateway(bool etl, bool system)
    {
        _gateways.Setup(g => g.Get(Declared)).Returns(GenericResult<IConfigurationGateway>.Success(ConfigurationGateway(system)));
        return DeclaredStoreDoubles.DataGateway(etl, _connections.Object, _stores.Object, _gateways.Object, DeclaredStoreDoubles.Caller(system), _platformConnections.Object);
    }

    private T Called<T>(string call, T answer)
    {
        _calls.Add(call);
        return answer;
    }
}
