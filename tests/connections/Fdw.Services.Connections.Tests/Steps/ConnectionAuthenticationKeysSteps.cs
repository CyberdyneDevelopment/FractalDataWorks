using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Connections.Abstractions;
using Fdw.Services.Connections.Endpoints;
using Fdw.Services.Connections.MsSql;
using Fdw.Services.Connections.MsSql.Authentication;
using Fdw.Services.Connections.MsSql.Validation;
using Microsoft.Extensions.Logging.Abstractions;
using Reqnroll;

namespace Fdw.Services.Connections.Tests.Steps;

/// <summary>
/// The steps of ConnectionAuthenticationKeys.feature (FDW-8468): a SQL Server connection goes through the endpoint behavior as the
/// create and update endpoints take it, from the request body the endpoints build.
/// </summary>
[Binding]
internal sealed class ConnectionAuthenticationKeysSteps
{
    private readonly ConnectionEndpointBehavior _behavior = SqlServerBehavior();
    private MsSqlConnectionConfiguration? _stored;
    private Result<IConnectionImplementationConfiguration>? _result;

    [Given("a stored SQL Server connection with Windows authentication and no authentication keys")]
    public void StoredWithoutKeys() => _stored = SqlServer("WindowsAuth");

    [Given("a stored SQL Server connection with Windows authentication whose authentication holds {string} as {string}")]
    public void StoredWithAKey(string key, string value)
    {
        _stored = SqlServer("WindowsAuth");
        _stored.AdditionalProperties[key] = value;
    }

    [Given("a stored SQL Server connection with SQL authentication for the user {string}")]
    public void StoredWithSqlAuthentication(string user)
    {
        _stored = SqlServer("SqlAuth");
        _stored.AdditionalProperties["Username"] = user;
        _stored.AdditionalProperties["SecretKeyName"] = "a-secret-key-name";
    }

    // What a person does with a read: sends back the fields and the authentication entries exactly as they are shown.
    [When("the connection is saved back as it is read")]
    public void SavedBackAsRead()
    {
        var shown = _behavior.Project(Stored(), NullLogger.Instance);
        shown.HasSucceeded(out var shownValue).ShouldBeTrue(shown.CurrentMessage);
        var settings = shownValue.ShouldBeOfType<JsonObject>();
        Update(new UpdateConnectionRequest
        {
            Server = settings["server"]!.GetValue<string>(),
            Port = settings["port"]!.GetValue<int>(),
            Database = settings["database"]!.GetValue<string>(),
            AuthenticationType = settings["authenticationType"]!.GetValue<string>(),
            TrustServerCertificate = settings["trustServerCertificate"]!.GetValue<bool>(),
            Encrypt = settings["encrypt"]!.GetValue<bool>(),
            Authentication = settings["additionalProperties"]!.AsObject()
                .ToDictionary(entry => entry.Key, entry => entry.Value?.GetValue<string>(), StringComparer.Ordinal),
        });
    }

    [When("an update sends the authentication key {string} as {string}")]
    public void UpdateSendsAKey(string key, string value)
        => Update(new UpdateConnectionRequest { Authentication = new Dictionary<string, string?> { [key] = value } });

    [When("an update changes only the database to {string}")]
    public void UpdateChangesTheDatabase(string database) => Update(new UpdateConnectionRequest { Database = database });

    [When("an update changes only the authentication type to {string}")]
    public void UpdateChangesTheAuthenticationType(string authenticationType)
        => Update(new UpdateConnectionRequest { AuthenticationType = authenticationType });

    [When("a SQL Server connection with Windows authentication is created with the authentication key {string} as {string}")]
    public void CreatedWithAKey(string key, string value)
        => _result = _behavior.Bind(
            ConnectionRequestBody.ForCreate(new CreateConnectionRequest
            {
                Name = "OpsDb",
                ServiceType = "MsSql",
                Server = "sql.example",
                Port = 1433,
                Database = "OpsDb",
                AuthenticationType = "WindowsAuth",
                Authentication = new Dictionary<string, string?> { [key] = value },
                Configuration = JsonSerializer.SerializeToElement(new JsonObject { ["defaultSchema"] = "dbo", ["maxSerialInsert"] = 1000 }),
            }),
            NullLogger.Instance);

    [Then("the connection is saved")]
    public void IsSaved() => Result().IsSuccess.ShouldBeTrue(Result().CurrentMessage);

    [Then("the update is refused with {string}")]
    public void IsRefusedWith(string code)
    {
        Result().IsFailure.ShouldBeTrue();
        Result().Messages[^1].Code.ShouldBe(code);
    }

    // What the caller is told is the message's client text; its log text is not answered to them.
    [Then("the caller is told {string}")]
    public void CallerIsTold(string text) => ClientText().ShouldContain(text, Case.Sensitive);

    // Neither the caller nor the log is told it.
    [Then("nothing says {string}")]
    public void NothingSays(string text)
    {
        ClientText().ShouldNotContain(text, Case.Sensitive);
        Result().CurrentMessage.ShouldNotBeNull().ShouldNotContain(text, Case.Sensitive);
    }

    [Then("the saved connection's authentication key {string} is blank")]
    public void SavedKeyIsBlank(string key)
        => Result().ShouldHaveSucceeded().ShouldBeOfType<MsSqlConnectionConfiguration>().AdditionalProperties[key].ShouldBe(string.Empty);

    private void Update(UpdateConnectionRequest request)
        => _result = _behavior.Merge(ConnectionRequestBody.ForUpdate(request), Stored(), NullLogger.Instance);

    private MsSqlConnectionConfiguration Stored() => _stored.ShouldNotBeNull();

    private Result<IConnectionImplementationConfiguration> Result() => _result.ShouldNotBeNull();

    private string ClientText() => Result().Messages[^1].ShouldBeAssignableTo<IClientMessage>().ShouldNotBeNull().ClientText;

    // The rules the SQL Server connection kind states for its endpoints: its field alias, its validator and whose keys its
    // authentication dictionary holds.
    private static ConnectionEndpointBehavior SqlServerBehavior()
    {
        var behavior = new ConnectionEndpointBehavior(typeof(MsSqlConnectionConfiguration));
        behavior.Alias("authentication", nameof(MsSqlConnectionConfiguration.AdditionalProperties));
        behavior.ValidateWith(new MsSqlConnectionConfigurationValidator(), "MsSql");
        behavior.Authentication(
            nameof(MsSqlConnectionConfiguration.AdditionalProperties),
            "MsSql",
            configuration => MsSqlAuthenticationTypes.ByName(((MsSqlConnectionConfiguration)configuration).AuthenticationType));
        return behavior;
    }

    private static MsSqlConnectionConfiguration SqlServer(string authenticationType)
        => new()
        {
            Id = Guid.CreateVersion7(),
            Name = "OpsDb",
            Domain = "Connection",
            Implementation = "MsSql",
            Server = "sql.example",
            Database = "OpsDb",
            Port = 1433,
            DefaultSchema = "dbo",
            AuthenticationType = authenticationType,
            MaxSerialInsert = 1000,
        };
}
