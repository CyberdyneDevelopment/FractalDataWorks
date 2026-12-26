using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Abstractions;
using Fdw.Configuration;
using Fdw.Data.Abstractions.Mappers.PocoMappers;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Http;
using Fdw.Services.Connections.Http.Validation;
using Fdw.Services.Connections.MsSql;
using Fdw.Services.Connections.MsSql.Validation;
using Fdw.Services.Data.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;

namespace Fdw.Services.Connections.Tests.Steps;

/// <summary>
/// The steps of ConnectionSlotValues.feature (FDW-8433): the connection provider reads a stored row and builds the connection; the
/// implementation provider records the configuration it was handed.
/// </summary>
/// <remarks>The scenarios set placeholder variables, which are process-wide, so the feature does not run beside others.</remarks>
[Binding]
internal sealed class ConnectionSlotValuesSteps : IDisposable
{
    private static readonly string[] Variables = ["ports__web", "databases__devOpsDb", "services__scheduler__address"];

    // The variables a scenario may set, each with its value before the scenario: what Dispose puts back.
    private readonly Dictionary<string, string?> _previous =
        Variables.ToDictionary(variable => variable, variable => Environment.GetEnvironmentVariable(variable), StringComparer.Ordinal);
    private IConnectionImplementationConfiguration? _stored;
    private IConnectionImplementationConfiguration? _built;
    private IGenericResult<IGenericConnection>? _result;

    public ConnectionSlotValuesSteps()
    {
        foreach (var variable in _previous.Keys)
            Environment.SetEnvironmentVariable(variable, null);
    }

    public void Dispose()
    {
        foreach (var (variable, value) in _previous)
            Environment.SetEnvironmentVariable(variable, value);
    }

    [Given("the environment states {string} as {string}")]
    public void EnvironmentStates(string name, string value) => State(name, value);

    // Only a variable the scenario puts back may be set.
    private void State(string name, string? value)
    {
        _previous.Keys.ShouldContain(name);
        Environment.SetEnvironmentVariable(name, value);
    }

    [Given("a stored Http connection {string} with the address {string}")]
    public void StoredHttp(string name, string address)
        => _stored = new HttpConnectionConfiguration
        {
            Id = Guid.CreateVersion7(),
            Name = name,
            Domain = "Connection",
            Implementation = "Http",
            BaseUrl = address,
            Protocol = "Rest",
            AuthenticationType = "None",
        };

    [Given("a stored SQL Server connection {string} with the database {string}")]
    public void StoredSqlServer(string name, string database)
        => _stored = new MsSqlConnectionConfiguration
        {
            Id = Guid.CreateVersion7(),
            Name = name,
            Domain = "Connection",
            Implementation = "MsSql",
            Server = "sql.example",
            Database = database,
            Port = 1433,
            DefaultSchema = "dbo",
            AuthenticationType = "WindowsAuth",
            MaxSerialInsert = 100,
        };

    [When("the connection {string} is resolved")]
    public async Task Resolve(string name)
    {
        var stored = Stored();
        var rows = new Mock<IConnectionConfigurationProvider>();
        rows.Setup(r => r.Get(name, It.IsAny<int>(), It.IsAny<ConfigurationReadOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IConnectionImplementationConfiguration>.Success(stored));

        var implementation = new Mock<IImplementationServiceProvider<IGenericConnection, IConnectionImplementationConfiguration>>();
        implementation.Setup(i => i.Create(It.IsAny<IConnectionImplementationConfiguration>(), It.IsAny<CancellationToken>()))
            .Callback<IConnectionImplementationConfiguration, CancellationToken>((configuration, _) => _built = configuration)
            .ReturnsAsync(GenericResult<IGenericConnection>.Success(new Mock<IGenericConnection>().Object));

        var connections = new ConnectionProvider(new DisabledStatesDouble(), new PurposeGateDouble(), NullLogger<ConnectionProvider>.Instance, new SlotValues());
        connections.Register(rows.Object).IsSuccess.ShouldBeTrue();
        connections.Register(stored.Implementation, () => implementation.Object).IsSuccess.ShouldBeTrue();

        _result = await connections.Get(name, CancellationToken.None);
    }

    [Then("the Http connection is built with the address {string}")]
    public void BuiltWithAddress(string address) => Built().ShouldBeOfType<HttpConnectionConfiguration>().BaseUrl.ShouldBe(address);

    [Then("the SQL Server connection is built with the database {string}")]
    public void BuiltWithDatabase(string database) => Built().ShouldBeOfType<MsSqlConnectionConfiguration>().Database.ShouldBe(database);

    [Then("the stored Http row still states the address {string}")]
    public void HttpStill(string address) => Http().BaseUrl.ShouldBe(address);

    [Then("the stored SQL Server row still states the database {string}")]
    public void SqlServerStill(string database) => Sql().Database.ShouldBe(database);

    [Then("resolving fails and says {string}")]
    public void FailsAndSays(string text)
    {
        var result = Result();
        result.IsFailure.ShouldBeTrue();
        string.Join(" | ", result.Messages.Select(message => message.Message)).ShouldContain(text, Case.Sensitive);
    }

    [Then("no connection is built")]
    public void NothingBuilt() => _built.ShouldBeNull();

    [Then("the Http validator accepts the stored row")]
    public void HttpAccepted() => new HttpConnectionConfigurationValidator().Validate(Http()).Errors.ShouldBeEmpty();

    [Then("the SQL Server validator accepts the stored row")]
    public void SqlServerAccepted() => new MsSqlConnectionConfigurationValidator().Validate(Sql()).Errors.ShouldBeEmpty();

    [Then("a save of the stored Http row writes {string} as {string}")]
    public void HttpSaveWrites(string column, string value) => Writes(new HttpConnectionConfigurationPocoMapper().MapToParameters(Http()), column, value);

    [Then("a save of the stored SQL Server row writes {string} as {string}")]
    public void SqlServerSaveWrites(string column, string value) => Writes(new MsSqlConnectionConfigurationPocoMapper().MapToParameters(Sql()), column, value);

    private static void Writes(IReadOnlyDictionary<string, object?> parameters, string column, string value)
    {
        parameters[column].ShouldBe(value);
        parameters.Keys.ShouldNotContain(key => key.Contains("SlotPlaceholder", StringComparison.Ordinal));
    }

    private IConnectionImplementationConfiguration Built()
    {
        Result().IsSuccess.ShouldBeTrue(Result().CurrentMessage);
        return _built.ShouldNotBeNull();
    }

    private IConnectionImplementationConfiguration Stored() => _stored ?? throw new InvalidOperationException("The scenario states no row.");

    private HttpConnectionConfiguration Http() => Stored().ShouldBeOfType<HttpConnectionConfiguration>();

    private MsSqlConnectionConfiguration Sql() => Stored().ShouldBeOfType<MsSqlConnectionConfiguration>();

    private IGenericResult<IGenericConnection> Result() => _result ?? throw new InvalidOperationException("The scenario reads the result before it resolved.");
}
