using System;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>The request bodies the domain list scenarios send, in the shapes the create and change routes take.</summary>
internal static class DomainListBodies
{
    private const string RunRoleVariable = "FDW_SCENARIO_RUN_ROLE";
    private const string NotificationVariable = "FDW_SCENARIO_NOTIFICATION";
    private const string SecretManagerVariable = "FDW_SCENARIO_SECRET_MANAGER";

    // One SQL source whose output is dropped: a graph with no destination needs no table of its own.
    // A pipeline belongs to an organization (PIPELINEOWNER-20006 refuses one that states none and whose maker acts in none): the scenario organization's.
    internal static object Pipeline(string name, string? description, string? parameterDescription, Guid orgId) => new
    {
        name,
        description,
        orgId,
        implementation = "Graph",
        isEnabled = false,
        linkCapacity = 10,
        maxParallelRuns = 1,
        overflowBehavior = "Refuse",
        parameters = parameterDescription is null
            ? Array.Empty<object>()
            : [new { name = "ScenarioParameter", dataType = "String", isRequired = false, description = parameterDescription }],
        components = new[]
        {
            new
            {
                name = "read",
                kind = "SqlSource",
                settings = new { dataStore = ScenarioHost.Required(ScenarioHost.DataStoreVariable), script = "SELECT 1 AS One", maxRows = 10, batchSize = 10, stage = 1 },
            },
        },
        links = Array.Empty<object>(),
        dropped = new[] { new { component = "read", node = "output" } },
    };

    internal static object Script(string name, string? description) => new
    {
        name,
        description,
        connection = ScenarioHost.Required(ScenarioHost.DataStoreVariable),
        kind = "Query",
        text = "SELECT 1 AS One",
        parameters = Array.Empty<object>(),
    };

    internal static object Webhook(string name, string? description, string pipeline) => new
    {
        name,
        description,
        pipeline,
        enabled = false,
        runRoles = new[] { ScenarioHost.Required(RunRoleVariable) },
        parameters = Array.Empty<object>(),
    };

    internal static object Calculation(string name, string? description) => new
    {
        name,
        description,
        calculationEntityType = "Windowed",
        resultDataTypeName = "Int32",
        resultFieldName = "ScenarioRow",
        configuration = new { targetField = "ScenarioField", windowFunction = "RowNumber" },
        isEnabled = false,
        inputs = Array.Empty<object>(),
    };

    internal static object Notification(string name, string? description) => new
    {
        name,
        description,
        notificationType = "Console",
        isEnabled = false,
        settings = new { },
    };

    internal static object NotificationRule(string name, string? description) => new
    {
        name,
        description,
        isEnabled = false,
        notificationServiceType = "Console",
        notificationServiceName = ScenarioHost.Required(NotificationVariable),
        severity = "Info",
    };

    internal static object Role(string name, string? displayName, string? description) => new
    {
        name,
        displayName,
        description,
        isTenantScoped = true,
    };

    // A HashiCorpVault manager, the one kind whose body takes a description (HashiCorpVaultConfiguration states it), with every member of its configuration stated:
    // a member the request leaves out is read from a setting for the caller's tenant (SETTINGS-22056 when none holds it). Why an address under .invalid: the manager is
    // only listed and searched, and nothing asks it for a secret. The Jwt method stores no secret of its own, so it names no secret manager and no key.
    internal static object SecretManager(string name, string? description) => new
    {
        name,
        secretManagerType = "HashiCorpVault",
        configuration = new
        {
            Address = "https://scenario.invalid:8200",
            VaultNamespace = (string?)null,
            Engine = "KeyValue",
            Mount = "secret",
            AuthMethod = "Jwt",
            AuthMount = "jwt",
            AuthRoleId = "scenario",
            AuthSecretManagerName = (string?)null,
            AuthSecretKeyName = (string?)null,
            AuthAssertionLocation = "SCENARIO_NO_ASSERTION",
            Description = description,
        },
    };

    // Why an address under .invalid: the identity is only listed and searched, and nothing asks it for a token. Why the secret manager and key are stated: the route refuses an identity
    // without them, and only a platform administrator states them (FDW-9223), so the secrets person makes the identity (DomainList.StatesSecretReference).
    internal static object Identity(string name, string? description) => new
    {
        name,
        description,
        implementation = "ClientCredentials",
        secretManagerName = ScenarioHost.Required(SecretManagerVariable),
        secretKeyName = "ScenarioNoSecret",
        issuer = "https://scenario.invalid",
        tokenEndpoint = "https://scenario.invalid/token",
        clientId = "scenario",
    };
}
