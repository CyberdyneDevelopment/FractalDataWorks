using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Configuration.Endpoints;
using Fdw.Data.Abstractions;
using Fdw.Data.MsSql.Tests.RealMsSql;
using Fdw.Results;
using Fdw.Services.Data;
using Fdw.Services.Data.Abstractions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;
using Reqnroll.UnitTestProvider;

namespace Fdw.Data.MsSql.Tests.Bindings;

/// <summary>The steps of ConfigurationInstancesAreListed.feature (FDW-10717).</summary>
[Binding]
[Scope(Tag = "FDW-10717")]
internal sealed class ConfigurationInstancesAreListedSteps(IUnitTestRuntimeProvider runtime)
{
    private static ConfigurationInstanceDatabaseFixture? _database;
    private static IDataStore? _store;

    private readonly Guid _role = Guid.NewGuid();
    private List<ConfigurationInstanceSummaryResponse>? _instances;
    private int _status;

    private static ConfigurationInstanceDatabaseFixture Database => _database.ShouldNotBeNull();

    private static SqlServerConfigurationGateway Gateway => new(_store.ShouldNotBeNull(), Database.Open);

    private static ConfigurationContainerLookup Lookup => new(() => Result<IReadOnlyList<IDataStore>>.Succeeded([_store.ShouldNotBeNull()]));

    [BeforeFeature("FDW-10717")]
    public static async Task CreateTheDatabase()
    {
        _database = new ConfigurationInstanceDatabaseFixture();
        await _database.InitializeAsync();
    }

    [AfterFeature("FDW-10717")]
    public static async Task DropTheDatabase()
    {
        if (_database is not null)
            await _database.DisposeAsync();
    }

    [BeforeScenario("FDW-10717")]
    public async Task EmptyTheTables()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(RealMsSqlFixture.ConnectionVariable)))
        {
            runtime.TestIgnore($"Set {RealMsSqlFixture.ConnectionVariable} to run the scenarios that write to a scratch database.");
            return;
        }

        _store ??= await Database.Store();
        await Run("DELETE FROM authz.Role; DELETE FROM catalog.GlossaryTerm; DELETE FROM usr.Users;");
    }

    [Given("the role {string} created at {string}")]
    public Task ARole(string name, string createdAt) => Run(
        "INSERT INTO authz.Role (Id, [Name], Domain, Implementation, IsTenantScoped, CreatedAt) VALUES (@id, @name, 'Role', 'Default', 0, @createdAt);",
        ("@id", _role), ("@name", name), ("@createdAt", DateTimeOffset.Parse(createdAt, CultureInfo.InvariantCulture)));

    [Given("a retired version {string} of the role {string}")]
    public static Task ARetiredVersion(string retired, string current) => Run(
        "INSERT INTO authz.Role (Id, [Name], Domain, Implementation, IsTenantScoped, IsCurrent) SELECT Id, @retired, Domain, Implementation, IsTenantScoped, 0 FROM authz.Role WHERE [Name] = @current;",
        ("@retired", retired), ("@current", current));

    [Given("the deleted role {string}")]
    public static Task ADeletedRole(string name) => Run(
        "INSERT INTO authz.Role (Id, [Name], Domain, Implementation, IsTenantScoped, IsDeleted) VALUES (@id, @name, 'Role', 'Default', 0, 1);",
        ("@id", Guid.NewGuid()), ("@name", name));

    [Given("the glossary term {string}")]
    public static Task AGlossaryTerm(string name) => Run(
        "INSERT INTO catalog.GlossaryTerm (Id, [Name], Domain, Implementation, Definition, Owner) VALUES (@id, @name, 'GlossaryTerm', 'Default', 'A definition.', 'Finance');",
        ("@id", Guid.NewGuid()), ("@name", name));

    [Given("the user {string}")]
    public static Task AUser(string name) => Run(
        "INSERT INTO usr.Users (Id, [Name], Domain, Implementation) VALUES (@id, @name, 'Users', 'Default');",
        ("@id", Guid.NewGuid()), ("@name", name));

    [Given("the table of glossary terms is gone")]
    public static Task TheTableIsGone() => Run("EXEC sys.sp_rename 'catalog.GlossaryTerm', 'GlossaryTermGone';");

    [AfterScenario("FDW-10717")]
    public static async Task PutTheTableBack()
    {
        if (_store is not null)
            await Run("IF OBJECT_ID('catalog.GlossaryTermGone') IS NOT NULL EXEC sys.sp_rename 'catalog.GlossaryTermGone', 'GlossaryTerm';");
    }

    [When("the configuration instances are listed")]
    public async Task TheInstancesAreListed()
    {
        var endpoint = Factory.Create<ListEndpoint>(Gateway, Lookup);
        await endpoint.HandleAsync(new ListConfigurationInstancesRequest(), TestContext.Current.CancellationToken);
        _status = endpoint.HttpContext.Response.StatusCode;
        _instances = endpoint.Response;
    }

    [When("the instance {string} of {string} is read")]
    public async Task AnInstanceIsRead(string name, string category)
    {
        var endpoint = Factory.Create<GetEndpoint>(Gateway, Lookup);
        await endpoint.HandleAsync(new GetConfigurationInstanceRequest { Category = category, Name = name }, TestContext.Current.CancellationToken);
        _status = endpoint.HttpContext.Response.StatusCode;
    }

    [Then("the answer has {int} instances")]
    public void TheAnswerHas(int count)
    {
        _status.ShouldBe(200);
        _instances.ShouldNotBeNull().Count.ShouldBe(count);
    }

    [Then("the instance {string} of {string} was created at {string}")]
    public void TheInstanceWasCreatedAt(string name, string category, string createdAt)
        => Instance(name, category).CreatedAt.ShouldBe(DateTime.Parse(createdAt, CultureInfo.InvariantCulture));

    [Then("the instance {string} of {string} has no creation time")]
    public void TheInstanceHasNoCreationTime(string name, string category) => Instance(name, category).CreatedAt.ShouldBeNull();

    [Then("{string} is not in the answer")]
    public void ItIsNotInTheAnswer(string text)
    {
        _status.ShouldBe(200);
        JsonSerializer.Serialize(_instances.ShouldNotBeNull()).ShouldNotContain(text);
    }

    [Then("the route answers {int}")]
    public void TheRouteAnswers(int status) => _status.ShouldBe(status);

    [Then("the route answers no list")]
    public void TheRouteAnswersNoList() => _status.ShouldBeGreaterThanOrEqualTo(500);

    private ConfigurationInstanceSummaryResponse Instance(string name, string category)
        => _instances.ShouldNotBeNull().Single(instance =>
            string.Equals(instance.Name, name, StringComparison.Ordinal) && string.Equals(instance.Category, category, StringComparison.Ordinal));

    private static async Task Run(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = await Database.Open();
        await using var command = new SqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value);

        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    private sealed class ListEndpoint(IConfigurationGatewayProvider gateways, IConfigurationContainerLookup lookup)
        : ListConfigurationInstancesEndpointBase(gateways, lookup, NullLogger<ListConfigurationInstancesEndpointBase>.Instance);

    private sealed class GetEndpoint(IConfigurationGatewayProvider gateways, IConfigurationContainerLookup lookup)
        : GetConfigurationInstanceEndpointBase(gateways, lookup, NullLogger<GetConfigurationInstanceEndpointBase>.Instance)
    {
        protected override Result<Type> ConfigurationTypeOf(IDataContainer container) => Result<Type>.Succeeded(typeof(object));
    }
}
