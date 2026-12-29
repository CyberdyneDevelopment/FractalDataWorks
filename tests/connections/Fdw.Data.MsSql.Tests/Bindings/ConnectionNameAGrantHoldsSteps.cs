using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Data.MsSql.Tests.RealMsSql;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Connections;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Configuration;
using Fdw.Services.Connections.Sqlite;
using Fdw.Services.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Reqnroll.UnitTestProvider;
using Shouldly;
using Xunit;

namespace Fdw.Data.MsSql.Tests.Bindings;

/// <summary>The steps of ConnectionNameAGrantHolds.feature (FDW-11041).</summary>
[Binding]
[Scope(Tag = "FDW-11041")]
internal sealed class ConnectionNameAGrantHoldsSteps(IUnitTestRuntimeProvider runtime)
{
    private const string Grant = "ConnectionGrant";

    private readonly Guid _tenant = Guid.NewGuid();
    private ConnectionGrantDatabaseFixture? _database;
    private ConnectionConfigurationProvider? _connections;
    private ConnectionConfigurationProvider? _platform;
    private ConnectionGrantConfigurationProvider? _grants;
    private string? _grantName;
    private IConnectionPurposeGate? _gateWithoutNames;
    private IGenericResult? _answer;

    private ConnectionGrantDatabaseFixture Database => _database.ShouldNotBeNull();

    private ConnectionConfigurationProvider Connections => _connections.ShouldNotBeNull();

    // A writer of the global tenant, whose connections every tenant reads.
    private ConnectionConfigurationProvider Platform => _platform.ShouldNotBeNull();

    private ConnectionGrantConfigurationProvider Grants => _grants.ShouldNotBeNull();

    private IGenericResult Answer => _answer.ShouldNotBeNull();

    [BeforeScenario("FDW-11041")]
    public async Task MakeTheHost()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(RealMsSqlFixture.ConnectionVariable)))
            runtime.TestIgnore($"Set {RealMsSqlFixture.ConnectionVariable} to run the scenarios that write to a scratch database.");

        var database = new ConnectionGrantDatabaseFixture();
        _database = database;
        await database.InitializeAsync();
        var store = await database.Store();
        var gateway = new SqlServerConfigurationGateway(store, () => database.OpenIn(_tenant)) { ActiveTenant = _tenant };
        _connections = ConnectionsOver(gateway, () => _gateWithoutNames);
        _platform = ConnectionsOver(
            new SqlServerConfigurationGateway(store, () => database.OpenIn(PlatformTenants.GlobalTenant)) { ActiveTenant = PlatformTenants.GlobalTenant }, () => null);

        _grants = new ConnectionGrantConfigurationProvider(
            NullLogger<ConnectionGrantConfigurationProvider>.Instance, gateway, ScopedDomainsFixture.StoreName, "tenant", Grant);
        _grants.Register(Grant, new ConnectionGrantImplementationConfigurationProvider(
            NullLogger<ConnectionGrantImplementationConfigurationProvider>.Instance, gateway, ScopedDomainsFixture.StoreName, "tenant", "ConnectionGrantConfiguration"));
    }

    [AfterScenario("FDW-11041")]
    public async Task DropTheDatabase()
    {
        if (_database is not null)
            await _database.DisposeAsync();
    }

    [Given("a tenant is granted the connection {string} for Documents")]
    public async Task ATenantIsGranted(string name)
    {
        await AConnectionExists(name, "documents.db");
        await TheGrantIsMade(name);
    }

    private async Task TheGrantIsMade(string name)
    {
        _grantName = $"{_tenant}:Documents:{name}";
        var granted = await Grants.Save(
            new ConnectionGrantImplementationConfiguration { Name = _grantName, GranteeTenantId = _tenant, ConnectionName = name, Purpose = "Documents" },
            Grant, Grant, _grantName, TestContext.Current.CancellationToken);
        granted.IsSuccess.ShouldBeTrue(granted.CurrentMessage);
    }

    [Given("a tenant is granted the shared connection {string} for Documents")]
    public async Task ATenantIsGrantedAShared(string name)
    {
        var made = await Platform.Save(Connection("documents.db"), "Connection", "Sqlite", name, TestContext.Current.CancellationToken);
        made.IsSuccess.ShouldBeTrue(made.CurrentMessage);
        await TheGrantIsMade(name);
    }

    [Given("a connection {string} exists on {string}")]
    public async Task AConnectionExists(string name, string source)
    {
        var made = await Save(name, source);
        made.IsSuccess.ShouldBeTrue(made.CurrentMessage);
    }

    [Given("the connection {string} is removed")]
    public async Task TheConnectionIsRemoved(string name)
    {
        var removed = await Connections.Delete(name, TestContext.Current.CancellationToken);
        removed.IsSuccess.ShouldBeTrue(removed.CurrentMessage);
    }

    [Given("the grant has ended")]
    public async Task TheGrantHasEnded()
    {
        var ended = await Grants.Delete(_grantName.ShouldNotBeNull(), TestContext.Current.CancellationToken);
        ended.IsSuccess.ShouldBeTrue(ended.CurrentMessage);
    }

    [Given("the grants cannot be read")]
    public Task TheGrantsCannotBeRead() => Database.Rows("EXEC sys.sp_rename N'tenant.ConnectionGrantConfiguration', N'ConnectionGrantConfigurationAway';");

    [Given("the gate of the host does not check names")]
    public void TheGateDoesNotCheckNames() => _gateWithoutNames = Mock.Of<IConnectionPurposeGate>();

    [When("a connection {string} is made on {string}")]
    public async Task AConnectionIsMade(string name, string source) => _answer = await Save(name, source);

    [When("the connection {string} is renamed to {string}")]
    public async Task TheConnectionIsRenamed(string name, string newName)
    {
        var rows = await Database.Rows(
            "SELECT d.Id, i.DataSource FROM conn.Connection d JOIN conn.SqliteConnectionConfiguration i ON i.ConnectionRowId = d.RowId AND i.IsCurrent = 1 "
            + "WHERE d.[Name] = @name AND d.IsCurrent = 1 AND d.IsDeleted = 0;",
            ("@name", name));
        var stored = rows.ShouldHaveSingleItem();
        var renamed = Connection((string)stored["DataSource"]!);
        renamed.Id = (Guid)stored["Id"]!;
        _answer = await Connections.Update(renamed, "Connection", "Sqlite", newName, TestContext.Current.CancellationToken);
    }

    [Then("the name {string} leads to no connection")]
    public async Task TheNameLeadsNowhere(string name) => (await Sources(name)).ShouldBeEmpty();

    [Then("the name {string} leads to {string}")]
    public async Task TheNameLeadsTo(string name, string source) => (await Sources(name)).ShouldHaveSingleItem().ShouldBe(source);

    [Then("the connection is saved")]
    public void TheConnectionIsSaved() => Answer.IsSuccess.ShouldBeTrue(Answer.CurrentMessage);

    [Then("the save is refused because a grant for Documents holds the name")]
    public void TheSaveIsRefusedForTheGrant()
    {
        Answer.IsFailure.ShouldBeTrue();
        Answer.Code.ShouldNotBeNull().Name.ShouldBe("ConnectionNameGranted");
        var message = Answer.CurrentMessage.ShouldNotBeNull();
        message.ShouldContain("a grant for Documents");
        message.ShouldContain("end the grant");
        message.ShouldNotContain(_tenant.ToString());
    }

    [Then("the save is refused because another tenant has the name")]
    public void TheSaveIsRefusedForTheTenant()
    {
        Answer.IsFailure.ShouldBeTrue();
        Answer.Messages.Select(message => message.Code).ShouldContain("SERVICES-41065");
        Answer.CurrentMessage.ShouldNotBeNull().ShouldNotContain("grant");
    }

    [Then("the save is refused because the grants could not be read")]
    public void TheSaveIsRefusedForTheRead()
    {
        Answer.IsFailure.ShouldBeTrue();
        Answer.Messages.Select(message => message.Code).ShouldContain("CONNECTIONS-90010");
    }

    [Then("the save is refused because names cannot be checked")]
    public void TheSaveIsRefusedWithoutANameGate()
    {
        Answer.IsFailure.ShouldBeTrue();
        Answer.Messages.Select(message => message.Code).ShouldContain("CONNECTIONS-90012");
    }

    private static ConnectionConfigurationProvider ConnectionsOver(SqlServerConfigurationGateway gateway, Func<IConnectionPurposeGate?> replaced)
    {
        ConnectionConfigurationProvider? connections = null;
        var gate = new ConnectionPurposeGate(
            gateway, ScopedDomainsFixture.StoreName, Mock.Of<IDeclaredDocumentRecordConnectionProvider>(), Mock.Of<IDeclaredConnectionProvider>(),
            new Lazy<IConnectionConfigurationProvider>(() => connections.ShouldNotBeNull()), [], new AuthenticationContextAccessor());
        connections = ScopedDomains.Connections(
            gateway, ScopedDomains.Answering<IConfigurationPlacement>(), ScopedDomains.Answering<IConfigurationAppLinks>(), new Lazy<IConnectionPurposeGate>(() => replaced() is { } other ? other : gate));
        return connections;
    }

    private static SqliteConnectionConfiguration Connection(string source) => new()
    {
        DataSource = source,
        Mode = "ReadWriteCreate",
        Cache = "Default",
        ForeignKeys = true,
        AuthenticationType = "None",
        SchemaDiscovery = "None",
    };

    private Task<IGenericResult> Save(string name, string source)
        => Connections.Save(Connection(source), "Connection", "Sqlite", name, TestContext.Current.CancellationToken);

    // Where the current connections of a name point.
    private async Task<IReadOnlyList<string>> Sources(string name)
    {
        var rows = await Database.Rows(
            "SELECT i.DataSource FROM conn.Connection d JOIN conn.SqliteConnectionConfiguration i ON i.ConnectionRowId = d.RowId AND i.IsCurrent = 1 AND i.IsDeleted = 0 "
            + "WHERE d.[Name] = @name AND d.IsCurrent = 1 AND d.IsDeleted = 0;",
            ("@name", name));
        return [.. rows.Select(row => (string)row["DataSource"]!)];
    }
}
