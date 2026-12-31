using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Abstractions;
using Fdw.Data.Abstractions;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Results;
using Fdw.Services.EtlGateway;

namespace Fdw.Services.Etl.Tests.Gateway;

/// <summary>
/// Tests for the ETL gateway (FDW-1479): a script is refused without the DataEngineer role, for a store the host declares and when
/// it is unsound, and otherwise runs on the connection of the store, resolved by the store's name.
/// </summary>
public sealed class EtlGatewayServiceTests
{
    private static readonly Guid ConnectionId = Guid.NewGuid();

    private sealed class ScriptedConnection
    {
        // Whether it takes maintenance commands is set here, because a mock takes an interface only before its object is read.
        public ScriptedConnection(bool maintained, Result? limited)
        {
            Mock = new Mock<IDataConnection>();
            if (limited is { } answer)
            {
                Mock.As<ILimitsScripts>().Setup(c => c.ScriptsAreLimited()).Returns(answer);
            }

            Mock.As<IScriptedDataConnection>()
                .Setup(c => c.Execute(It.IsAny<IScriptedDataCommand<int>>(), It.IsAny<CancellationToken>()))
                .Returns((IScriptedDataCommand<int> command, CancellationToken token) =>
                {
                    Ran.Add(command);
                    return Task.FromResult<Result<int>>(Result<int>.Succeeded(1));
                });
            if (!maintained)
            {
                return;
            }

            Mock.As<IMaintainedDataConnection>()
                .Setup(c => c.Execute(It.IsAny<IMaintenanceCommand>(), It.IsAny<CancellationToken>()))
                .Returns((IMaintenanceCommand command, CancellationToken token) =>
                {
                    Maintained.Add(command);
                    return Task.FromResult<Result<MaintenanceOutcome>>(Result<MaintenanceOutcome>.Succeeded(new MaintenanceOutcome([], 0)));
                });
        }

        public Mock<IDataConnection> Mock { get; }

        public List<IScriptedDataCommand> Ran { get; } = [];

        public List<IMaintenanceCommand> Maintained { get; } = [];
    }

    private static (EtlGatewayService Sut, ScriptedConnection Connection, Mock<IDataConnectionProvider> Connections) Build(
        string[]? roles, bool hostDeclared = false, bool systemContext = false, Result<DataStoreReference>? lookup = null,
        Result<IDataConnection>? declared = null, bool maintained = false, bool globalTenant = false, Result? purpose = null,
        bool platformRows = false, bool limits = true, Result? limited = null, Result<IDataStoreImplementationConfiguration>? storeRead = null)
    {
        var connection = new ScriptedConnection(maintained, limits ? limited ?? Result.Succeeded() : default(Result?));
        var store = new Mock<IDataStoreImplementationConfiguration>();
        store.SetupGet(s => s.ConnectionId).Returns(ConnectionId);
        var stores = new Mock<IDomainConfigurationProvider<IDataStoreImplementationConfiguration>>();
        stores.Setup(p => p.Get("Warehouse", ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, It.IsAny<CancellationToken>()))
            .ReturnsAsync(storeRead ?? Result<IDataStoreImplementationConfiguration>.Succeeded(store.Object));
        var connections = new Mock<IDataConnectionProvider>();
        connections.Setup(p => p.Get(ConnectionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataConnection>.Succeeded(connection.Mock.Object));
        var dataStores = new Mock<IDataStoreProvider>();
        dataStores.Setup(p => p.GetReference("Warehouse", It.IsAny<CancellationToken>()))
            .ReturnsAsync(lookup ?? Result<DataStoreReference>.Succeeded(new DataStoreReference("Warehouse", hostDeclared ? null : ConnectionId, hostDeclared)));
        var declaredConnections = new Mock<IDeclaredConnectionProvider>();
        declaredConnections.Setup(p => p.Get("Warehouse", It.IsAny<CancellationToken>()))
            .ReturnsAsync(declared ?? Result<IDataConnection>.Succeeded(connection.Mock.Object));
        var caller = new Mock<IAuthenticationContext>();
        caller.SetupGet(c => c.Roles).Returns(roles ?? []);
        caller.SetupGet(c => c.IsSystemContext).Returns(systemContext);
        caller.SetupGet(c => c.ActiveTenantId).Returns(systemContext ? null : globalTenant ? AuthConstants.GlobalTenantId : Guid.CreateVersion7());
        caller.SetupGet(c => c.Claims).Returns(
            globalTenant ? new Dictionary<string, object>(StringComparer.Ordinal) { ["globalTenant"] = "true" } : new Dictionary<string, object>(StringComparer.Ordinal));
        var accessor = new Mock<IAuthenticationContextAccessor>();
        accessor.SetupGet(a => a.Current).Returns(roles is null && !systemContext ? null : caller.Object);
        var purposes = new Mock<IConnectionPurposeGate>(MockBehavior.Strict);
        purposes.Setup(p => p.Admit(ConnectionId, It.IsAny<CancellationToken>())).ReturnsAsync(purpose ?? Result.Succeeded());
        purposes.Setup(p => p.HoldsPlatformRows(ConnectionId, It.IsAny<CancellationToken>())).ReturnsAsync(Result<bool>.Succeeded(platformRows));
        var platformConnections = new Mock<IPlatformConnectionProvider>(MockBehavior.Strict);
        if (platformRows)
        {
            platformConnections.Setup(p => p.Get(ConnectionId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(Result<IDataConnection>.Succeeded(connection.Mock.Object));
        }

        return (new EtlGatewayService(stores.Object, connections.Object, platformConnections.Object, declaredConnections.Object, dataStores.Object, purposes.Object, accessor.Object), connection, connections);
    }

    private static ScriptRunCommand Command(string text = "DELETE FROM dbo.T") => new(text, []);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task ACallerWithoutTheDataEngineerRoleIsRefusedAndNoConnectionIsResolved()
    {
        var (sut, connection, connections) = Build(["Admin"]);

        var ran = await sut.Execute(Command(), "Warehouse", TestContext.Current.CancellationToken);

        ran.IsFailure.ShouldBeTrue();
        ran.CurrentMessage.ShouldNotBeNull().ShouldContain("DataEngineer");
        connection.Ran.ShouldBeEmpty();
        connections.Verify(p => p.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // FDW-10829
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AScriptOnAConnectionThatCannotKeepItInItsDatabaseIsRefused()
    {
        var (sut, connection, _) = Build(["DataEngineer"], limits: false);

        var ran = await sut.Execute(Command(), "Warehouse", TestContext.Current.CancellationToken);

        ran.IsFailure.ShouldBeTrue();
        ran.Messages[0].Code.ShouldBe("ETLGATEWAY-101417");
        connection.Ran.ShouldBeEmpty();
    }

    // FDW-10829
    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AScriptOnAConnectionThatDoesNotLimitItIsRefusedForTheConnectionsReason()
    {
        var (sut, connection, _) = Build(["DataEngineer"], limited: Failure.From(new GenericMessage("the sessions are not limited")));

        var ran = await sut.Execute(Command(), "Warehouse", TestContext.Current.CancellationToken);

        ran.IsFailure.ShouldBeTrue();
        ran.CurrentMessage.ShouldBe("the sessions are not limited");
        connection.Ran.ShouldBeEmpty();
    }

    // FDW-10801
    [Theory]
    [InlineData("Admin")]
    [InlineData("DataEngineer")]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AStoreWhoseConnectionServesAPurposeIsRefusedForThatWhateverTheRole(string role)
    {
        var refusal = Failure.From(new GenericMessage("the connection serves a purpose"));
        var (sut, connection, connections) = Build([role], purpose: refusal);

        var ran = await sut.Execute(Command(), "Warehouse", TestContext.Current.CancellationToken);

        ran.IsFailure.ShouldBeTrue();
        ran.CurrentMessage.ShouldBe("the connection serves a purpose");
        connection.Ran.ShouldBeEmpty();
        connections.Verify(p => p.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // FDW-10819
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AScriptOnAStoredStoreOfThePlatformIsRefusedInEveryTenant(bool globalTenant)
    {
        var (sut, connection, connections) = Build(["DataEngineer"], globalTenant: globalTenant, platformRows: true);

        var ran = await sut.Execute(Command(), "Warehouse", TestContext.Current.CancellationToken);

        ran.IsFailure.ShouldBeTrue();
        ClientTexts(ran.WithoutValue()).ShouldHaveSingleItem().ShouldContain("holds the platform's own rows");
        connection.Ran.ShouldBeEmpty();
        connections.Verify(p => p.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    // FDW-10819
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AStoredStoreOfThePlatformIsMaintainedForTheGlobalTenantAlone(bool globalTenant)
    {
        var (sut, connection, connections) = Build(["DataEngineer"], maintained: true, globalTenant: globalTenant, platformRows: true);

        var ran = await sut.Execute(EveryCommand()[0], "Warehouse", TestContext.Current.CancellationToken);

        ran.IsSuccess.ShouldBe(globalTenant, ran.CurrentMessage);
        connection.Maintained.Count.ShouldBe(globalTenant ? 1 : 0);
        connections.Verify(p => p.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TheSystemContextAloneIsRefused()
    {
        var (sut, connection, _) = Build([], systemContext: true);

        var ran = await sut.Execute(Command(), "Warehouse", TestContext.Current.CancellationToken);

        ran.IsFailure.ShouldBeTrue();
        connection.Ran.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AStoreTheHostDeclaresIsRefusedEvenToADataEngineer()
    {
        var (sut, connection, _) = Build(["DataEngineer"], hostDeclared: true);

        var ran = await sut.Execute(Command(), "Warehouse", TestContext.Current.CancellationToken);

        ran.IsFailure.ShouldBeTrue();
        ran.CurrentMessage.ShouldNotBeNull().ShouldContain("Warehouse");
        connection.Ran.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AHostDeclarationThatCannotBeReadRefusesTheScriptAndRunsNothing()
    {
        // Why: a lookup that broke says nothing about whether the store is the host's, so it is never read as "not the host's" (FDW-4281).
        var (sut, connection, connections) = Build(
            ["DataEngineer"], lookup: Failure.From(new GenericMessage("the configuration read broke")));

        var ran = await sut.Execute(Command(), "Warehouse", TestContext.Current.CancellationToken);

        ran.IsFailure.ShouldBeTrue();
        ran.CurrentMessage.ShouldNotBeNull().ShouldContain("could not be read");
        ran.Messages[0].Message.ShouldBe("the configuration read broke");
        connection.Ran.ShouldBeEmpty();
        connections.Verify(p => p.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AStoreTheProviderSaysDoesNotExistIsNotTheHostsAndGoesOnToBeResolved()
    {
        var (sut, connection, _) = Build(
            ["DataEngineer"], lookup: Failure.From(DataServiceResultCodes.ByName("DataStoreNotFound")));

        var ran = await sut.Execute(Command(), "Warehouse", TestContext.Current.CancellationToken);

        ran.HasSucceeded(out _).ShouldBeTrue();
        connection.Ran.Count.ShouldBe(1);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AnUnsoundScriptIsRefusedBeforeAnythingIsResolved()
    {
        var (sut, connection, connections) = Build(["DataEngineer"]);

        var ran = await sut.Execute(Command(" "), "Warehouse", TestContext.Current.CancellationToken);

        ran.IsFailure.ShouldBeTrue();
        connection.Ran.ShouldBeEmpty();
        connections.Verify(p => p.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ADataEngineerRunsTheScriptOnTheConnectionOfTheNamedStore()
    {
        var (sut, connection, _) = Build(["dataengineer"]);
        var command = Command();

        var ran = await sut.Execute(command, "Warehouse", TestContext.Current.CancellationToken);

        ran.HasSucceeded(out _).ShouldBeTrue(ran.CurrentMessage);
        connection.Ran.ShouldHaveSingleItem().ShouldBeSameAs(command);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "DataIntegrity")]
    public async Task AStoreWithNoNameIsRefused()
    {
        var (sut, _, _) = Build(["DataEngineer"]);

        var ran = await sut.Execute(Command(), " ", TestContext.Current.CancellationToken);

        ran.IsFailure.ShouldBeTrue();
    }

    // What the caller is shown: the mapper puts a message's client text in the answer, and a message with none leaves the caller the
    // category's generic title (FDW-3338: a script on a connection that could not be built answered "The request was invalid").
    private static List<string> ClientTexts(Result result)
        => result.Messages.OfType<IClientMessage>().Select(message => message.ClientText).ToList();

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task AFailureTheStoresConnectionReturnsNamesThatConnection()
    {
        var (sut, connection, _) = Build(["DataEngineer"]);
        connection.Mock.As<IScriptedDataConnection>()
            .Setup(c => c.Execute(It.IsAny<IScriptedDataCommand<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("The server was not found or was not accessible")));

        var ran = await sut.Execute(Command(), "Warehouse", TestContext.Current.CancellationToken);

        ran.IsFailure.ShouldBeTrue();
        ConnectionFailures.ConnectionOf(ran.WithoutValue()).ShouldBe(ConnectionId);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task AStoreWhoseConnectionTheProviderWillNotGiveNamesThatConnection()
    {
        var (sut, _, connections) = Build(["DataEngineer"]);
        connections.Setup(p => p.Get(ConnectionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("Connection 'Orders' has been disabled")));

        var ran = await sut.Execute(Command(), "Warehouse", TestContext.Current.CancellationToken);

        ran.IsFailure.ShouldBeTrue();
        ConnectionFailures.ConnectionOf(ran.WithoutValue()).ShouldBe(ConnectionId);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ARefusalNoConnectionRaisedNamesNone()
    {
        var (callerWithoutRole, _, _) = Build(["Reader"]);
        var (hostStore, _, _) = Build(["DataEngineer"], hostDeclared: true);
        var (unsound, _, _) = Build(["DataEngineer"]);

        var withoutRole = await callerWithoutRole.Execute(Command(), "Warehouse", TestContext.Current.CancellationToken);
        var host = await hostStore.Execute(Command(), "Warehouse", TestContext.Current.CancellationToken);
        var empty = await unsound.Execute(Command(" "), "Warehouse", TestContext.Current.CancellationToken);

        withoutRole.IsFailure.ShouldBeTrue();
        host.IsFailure.ShouldBeTrue();
        empty.IsFailure.ShouldBeTrue();
        ConnectionFailures.ConnectionOf(withoutRole.WithoutValue()).ShouldBeNull();
        ConnectionFailures.ConnectionOf(host.WithoutValue()).ShouldBeNull();
        ConnectionFailures.ConnectionOf(empty.WithoutValue()).ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public async Task AStoreWhoseConnectionCannotBeResolvedTellsTheCallerWhy()
    {
        var (sut, _, connections) = Build(["DataEngineer"]);
        connections.Setup(p => p.Get(ConnectionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage("Connection 'Orders' does not state MaxSerialInsert, the most rows an insert runs serially")));

        var ran = await sut.Execute(Command(), "Warehouse", TestContext.Current.CancellationToken);

        ran.IsFailure.ShouldBeTrue();
        var shown = ClientTexts(ran.WithoutValue()).ShouldHaveSingleItem();
        shown.ShouldContain("Warehouse");
        shown.ShouldContain("does not state MaxSerialInsert");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AReadThatBreaksTellsTheCallerItsCodeAndNotTheTextOfTheStore(bool storeBreaks)
    {
        var broken = new GenericMessage(MessageSeverity.Error, "Login failed for user 'svc_etl' on sql-17", "STORE-71000");
        var (sut, connection, connections) = Build(
            ["DataEngineer"], storeRead: storeBreaks ? Failure.From(broken) : default(Result<IDataStoreImplementationConfiguration>?));
        connections.Setup(p => p.Get(ConnectionId, It.IsAny<CancellationToken>())).ReturnsAsync(Failure.From(broken));

        var ran = await sut.Execute(Command(), "Warehouse", TestContext.Current.CancellationToken);

        ran.IsFailure.ShouldBeTrue();
        connection.Ran.ShouldBeEmpty();
        var shown = ClientTexts(ran.WithoutValue()).ShouldHaveSingleItem();
        shown.ShouldContain("Warehouse");
        shown.ShouldContain("(STORE-71000)");
        shown.ShouldNotContain("svc_etl");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public async Task AConnectionWithNoScriptExtensionTellsTheCallerWhy()
    {
        var (sut, _, connections) = Build(["DataEngineer"]);
        connections.Setup(p => p.Get(ConnectionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataConnection>.Succeeded(new Mock<IDataConnection>().Object));

        var ran = await sut.Execute(Command(), "Warehouse", TestContext.Current.CancellationToken);

        ran.IsFailure.ShouldBeTrue();
        ClientTexts(ran.WithoutValue()).ShouldHaveSingleItem().ShouldContain("does not take scripts on this host");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public async Task ACallerWithoutTheRoleIsToldWhichRoleIsNeeded()
    {
        var (sut, _, _) = Build(["Admin"]);

        var ran = await sut.Execute(Command(), "Warehouse", TestContext.Current.CancellationToken);

        ClientTexts(ran.WithoutValue()).ShouldHaveSingleItem().ShouldContain("DataEngineer");
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public async Task AStoreTheHostDeclaresAndAnUnsoundScriptTellTheCallerWhy()
    {
        var (hosted, _, _) = Build(["DataEngineer"], hostDeclared: true);
        var (sound, _, _) = Build(["DataEngineer"]);

        var declared = await hosted.Execute(Command(), "Warehouse", TestContext.Current.CancellationToken);
        var unsound = await sound.Execute(Command(" "), "Warehouse", TestContext.Current.CancellationToken);

        ClientTexts(declared.WithoutValue()).ShouldHaveSingleItem().ShouldContain("declared by the host");
        ClientTexts(unsound.WithoutValue()).ShouldHaveSingleItem().ShouldContain("is refused");
    }

    private static UpdateStatisticsCommand Statistics() => new(true, [], null);

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task ADataEngineerMaintainsAStoreWhoseConnectionTakesMaintenanceCommands()
    {
        var (sut, connection, _) = Build(["DataEngineer"], maintained: true);
        var command = Statistics();

        var ran = await sut.Execute(command, "Warehouse", TestContext.Current.CancellationToken);

        ran.HasSucceeded(out _).ShouldBeTrue(ran.CurrentMessage);
        connection.Maintained.ShouldHaveSingleItem().ShouldBeSameAs(command);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AMaintenanceCommandOfACallerWithoutTheRoleIsRefusedOnAnyStore(bool hostDeclared)
    {
        var (sut, connection, _) = Build(["Admin"], hostDeclared, maintained: true);

        var ran = await sut.Execute(Statistics(), "Warehouse", TestContext.Current.CancellationToken);

        ran.IsFailure.ShouldBeTrue();
        ClientTexts(ran.WithoutValue()).ShouldHaveSingleItem().ShouldContain("DataEngineer");
        connection.Maintained.ShouldBeEmpty();
    }

    private static IMaintenanceCommand[] EveryCommand() =>
    [
        new RebuildIndexesCommand(true, [], 5, 30, 1000, null),
        Statistics(),
        new BackUpLogCommand("/backups/log.trn", null),
        new CycleErrorLogCommand(null, null),
        new PurgeRowsCommand(new MaintainedObject("dbo", "Log"), "WrittenAt", DateTimeOffset.UnixEpoch, null, 100, null),
    ];

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task NoMaintenanceCommandOfATenantRunsOnAStoreTheHostDeclares()
    {
        var (sut, connection, _) = Build(["DataEngineer"], hostDeclared: true, maintained: true);

        foreach (var command in EveryCommand())
        {
            var ran = await sut.Execute(command, "Warehouse", TestContext.Current.CancellationToken);
            ran.IsFailure.ShouldBeTrue();
            ran.Messages[0].Code.ShouldBe("ETLGATEWAY-101415");
            ClientTexts(ran.WithoutValue()).ShouldHaveSingleItem().ShouldContain(HostStoreMaintenance.Refusal("Warehouse"));
        }

        connection.Maintained.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task TheGlobalTenantRequiresTheRoleOnAStoreTheHostDeclares()
    {
        var (sut, connection, _) = Build(["Admin"], hostDeclared: true, maintained: true, globalTenant: true);

        var ran = await sut.Execute(Statistics(), "Warehouse", TestContext.Current.CancellationToken);

        ClientTexts(ran.WithoutValue()).ShouldHaveSingleItem().ShouldContain("DataEngineer");
        connection.Maintained.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task EveryMaintenanceCommandRunsOnTheDeclaredConnectionOfAStoreTheHostDeclares()
    {
        var (sut, connection, connections) = Build(["DataEngineer"], hostDeclared: true, maintained: true, globalTenant: true);
        var commands = EveryCommand();

        foreach (var command in commands)
        {
            var ran = await sut.Execute(command, "Warehouse", TestContext.Current.CancellationToken);
            ran.IsSuccess.ShouldBeTrue(ran.CurrentMessage);
        }

        connection.Maintained.ShouldBe(commands);
        connections.Verify(p => p.Get(It.IsAny<Guid>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Security")]
    public async Task AScriptIsRefusedOnAStoreTheHostDeclaresThatIsMaintained()
    {
        var (sut, connection, _) = Build(["DataEngineer"], hostDeclared: true, maintained: true);

        var ran = await sut.Execute(Command(), "Warehouse", TestContext.Current.CancellationToken);

        ran.IsFailure.ShouldBeTrue();
        connection.Ran.ShouldBeEmpty();
    }

    [Fact]
    [Trait("Priority", "P1")]
    [Trait("Category", "Etl")]
    public async Task ADeclaredConnectionThatCannotBeBuiltTellsTheCallerWhy()
    {
        var (sut, _, _) = Build(["DataEngineer"], hostDeclared: true,
            declared: Failure.From(new GenericMessage("no connection of that name is declared")), maintained: true, globalTenant: true);

        var ran = await sut.Execute(Statistics(), "Warehouse", TestContext.Current.CancellationToken);

        ran.IsFailure.ShouldBeTrue();
        ClientTexts(ran.WithoutValue()).ShouldHaveSingleItem().ShouldContain("no connection of that name is declared");
        ConnectionFailures.ConnectionOf(ran.WithoutValue()).ShouldBeNull();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task AConnectionThatTakesMaintenanceCommandsAndNoScriptsIsMaintained()
    {
        var (sut, _, connections) = Build(["DataEngineer"]);
        var maintained = new Mock<IDataConnection>();
        maintained.As<IMaintainedDataConnection>()
            .Setup(c => c.Execute(It.IsAny<IMaintenanceCommand>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<MaintenanceOutcome>.Succeeded(new MaintenanceOutcome([], 7)));
        connections.Setup(p => p.Get(ConnectionId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Result<IDataConnection>.Succeeded(maintained.Object));

        var ran = await sut.Execute(Statistics(), "Warehouse", TestContext.Current.CancellationToken);
        var scripted = await sut.Execute(Command(), "Warehouse", TestContext.Current.CancellationToken);

        ran.ShouldHaveSucceeded().ShouldNotBeNull().Rows.ShouldBe(7);
        scripted.IsFailure.ShouldBeTrue();
    }

    [Fact]
    [Trait("Priority", "P0")]
    [Trait("Category", "Etl")]
    public async Task AStoreWhoseConnectionTakesOnlyScriptsIsNotMaintained()
    {
        var (sut, _, _) = Build(["DataEngineer"]);

        var ran = await sut.Execute(Statistics(), "Warehouse", TestContext.Current.CancellationToken);

        ran.IsFailure.ShouldBeTrue();
        ClientTexts(ran.WithoutValue()).ShouldHaveSingleItem().ShouldContain("cannot be maintained on this host");
    }
}
