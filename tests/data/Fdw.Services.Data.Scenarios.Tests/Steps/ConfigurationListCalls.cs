using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>
/// The calls to the connection, evaluation, transformation and workspace routes that the list search steps and their after-scenario hook share. The list of
/// a kind is at <c>/api/v1/{kind}s</c>.
/// </summary>
internal static class ConfigurationListCalls
{
    private const string Routes = "/api/v1";

    /// <summary>The file holding the create body of a connection this host accepts, without its name and description.</summary>
    private const string ConnectionBodyVariable = "FDW_SCENARIO_CONNECTION_BODY";

    internal static Task Create(ScenarioState state, ConfigurationListState lists, string kind, string name, string? description, CancellationToken cancellationToken)
        => Create(state, lists, kind, name, description, new Dictionary<string, string>(StringComparer.Ordinal), cancellationToken);

    // The fields beside the name and description (FDW-8168): a workspace's are members of its body, a connection's members of its configuration.
    internal static async Task Create(
        ScenarioState state, ConfigurationListState lists, string kind, string name, string? description, IReadOnlyDictionary<string, string> fields,
        CancellationToken cancellationToken)
    {
        var body = await Body(state, lists, kind, name, description, cancellationToken).ConfigureAwait(false);
        var answer = await state.SendAsAsync(
            Permission.Configure, HttpMethod.Post, $"{Routes}/{kind}s", WithFields(kind, body, fields), cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBeOneOf([200, 201], answer.Body);
    }

    internal static async Task SetEnvironment(ScenarioState state, string name, string environment, CancellationToken cancellationToken)
    {
        var body = JsonSerializer.Serialize(new { configuration = new { environment } });
        var answer = await state.SendAsAsync(
            Permission.Configure, HttpMethod.Patch, $"{Routes}/connections/{name}", body, cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
    }

    // An evaluation is changed with its whole body; the other three keep what a change leaves out. A connection takes its description as a member of its
    // configuration: the update request has no description of its own, so a top-level one is dropped (FDW-8397).
    internal static async Task Describe(
        ScenarioState state, ConfigurationListState lists, string kind, string name, string description, CancellationToken cancellationToken)
    {
        var body = kind switch
        {
            "evaluation" => await Body(state, lists, kind, name, description, cancellationToken).ConfigureAwait(false),
            "connection" => JsonSerializer.Serialize(new { configuration = new { description } }),
            _ => JsonSerializer.Serialize(new { description }),
        };
        var answer = await state.SendAsAsync(
            Permission.Configure, HttpMethod.Patch, $"{Routes}/{kind}s/{name}", body, cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
    }

    internal static Task<Answer> Read(ScenarioState state, string kind, string name, CancellationToken cancellationToken) =>
        state.SendAsAsync(Permission.Configure, HttpMethod.Get, $"{Routes}/{kind}s/{name}", null, cancellationToken);

    internal static async Task Remove(ScenarioState state, string kind, string name, CancellationToken cancellationToken)
    {
        var answer = await state.SendAsAsync(Permission.Configure, HttpMethod.Delete, $"{Routes}/{kind}s/{name}", null, cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBeOneOf([200, 204, 404], answer.Body);
    }

    // A policy is removed by its Id, after the evaluations whose rules fire it: a policy a rule still fires is refused (OPS-41010).
    internal static async Task RemovePolicy(ScenarioState state, Guid id, CancellationToken cancellationToken)
    {
        var answer = await state.SendAsAsync(Permission.Configure, HttpMethod.Delete, $"{Routes}/policies/{id:D}", null, cancellationToken).ConfigureAwait(false);
        Assert.True(answer.Status is 200 or 204 or 404, $"Removing the policy {id:D} answered {answer.Status}: {answer.Body}");
    }

    // An evaluation's rule fires a policy it states by Id (FDW-9493): the first evaluation of a scenario makes one StopRun policy through POST /policies, and every rule of
    // the scenario refers to it. The hook removes it after the evaluations.
    private static async Task<Guid> RulePolicy(ScenarioState state, ConfigurationListState lists, CancellationToken cancellationToken)
    {
        if (lists.Policies.Count > 0)
            return lists.Policies[0];

        var body = JsonSerializer.Serialize(new { name = $"ScenarioListPolicy{Guid.NewGuid():N}"[..34], type = "StopRun", configuration = new { } });
        var answer = await state.SendAsAsync(Permission.Configure, HttpMethod.Post, $"{Routes}/policies", body, cancellationToken).ConfigureAwait(false);
        Assert.True(answer.Status == 201, $"Making the policy the rules fire answered {answer.Status}: {answer.Body}");
        using var created = JsonDocument.Parse(answer.Body);
        var id = created.RootElement.GetProperty("id").GetGuid();
        lists.Policies.Add(id);
        return id;
    }

    // A page of the things with these ids, with the total (FDW-8294).
    internal static Task<Answer> ByIds(
        ScenarioState state, Permission person, string kind, List<string> ids, int skip, int take, CancellationToken cancellationToken)
    {
        var url = $"{Routes}/{kind}s?skip={skip}&take={take}&total=true";
        foreach (var id in ids)
            url += $"&id={Uri.EscapeDataString(id)}";
        return state.SendAsAsync(person, HttpMethod.Get, url, null, cancellationToken);
    }

    // A page of the things carrying the fixture tag (FDW-8294).
    internal static Task<Answer> Tagged(ScenarioState state, string kind, int skip, int take, CancellationToken cancellationToken) =>
        state.SendAsAsync(
            Permission.Configure, HttpMethod.Get, $"{Routes}/{kind}s?tag={Uri.EscapeDataString(DomainListCalls.FixtureTag)}&skip={skip}&take={take}", null,
            cancellationToken);

    internal static async Task LinkFixtureTag(ScenarioState state, string taggedKind, string id, CancellationToken cancellationToken)
    {
        var answer = await state.SendAsAsync(Permission.Configure, HttpMethod.Post, TagLink(taggedKind, id), "{}", cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBeOneOf([200, 201, 204], answer.Body);
    }

    internal static async Task UnlinkFixtureTag(ScenarioState state, string taggedKind, string id, CancellationToken cancellationToken)
    {
        var answer = await state.SendAsAsync(Permission.Configure, HttpMethod.Delete, TagLink(taggedKind, id), null, cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBeOneOf([200, 204, 404], answer.Body);
    }

    private static string TagLink(string taggedKind, string id) =>
        $"{Routes}/tags/{Uri.EscapeDataString(DomainListCalls.FixtureTag)}/things/{taggedKind}/{Uri.EscapeDataString(id)}";

    internal static Task<Answer> Search(
        ScenarioState state, Permission person, string kind, string text, string? match, int? skip, int? take, bool total, CancellationToken cancellationToken)
    {
        var url = $"{Routes}/{kind}s?q={Uri.EscapeDataString(text)}";
        if (match is not null)
            url += $"&match={Uri.EscapeDataString(match)}";
        if (skip is { } from)
            url += $"&skip={from}";
        if (take is { } most)
            url += $"&take={most}";
        if (total)
            url += "&total=true";
        return state.SendAsAsync(person, HttpMethod.Get, url, null, cancellationToken);
    }

    private static async Task<string> Body(
        ScenarioState state, ConfigurationListState lists, string kind, string name, string? description, CancellationToken cancellationToken) => kind switch
    {
        "connection" => Connection(name, description),
        "evaluation" => JsonSerializer.Serialize(new
        {
            name,
            description,
            type = "ComponentIo",
            isEnabled = true,
            firesOnEntry = false,
            parameters = Array.Empty<object>(),
            rules = new[]
            {
                new
                {
                    criteria = new { field = "rowsOut", @operator = "LessThan", value = 1 },
                    policyId = await RulePolicy(state, lists, cancellationToken).ConfigureAwait(false),
                },
            },
        }),
        "transformation" => JsonSerializer.Serialize(new
        {
            name,
            description,
            implementation = "Field",
            transformationType = "Trim",
            parameters = Array.Empty<object>(),
        }),
        "workspace" => JsonSerializer.Serialize(new { name, description, implementation = "DataWorkspace", status = "Active", visibility = "Private", joinPolicy = "Closed" }),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The scenario names a list this run does not know."),
    };

    private static string WithFields(string kind, string body, IReadOnlyDictionary<string, string> fields)
    {
        if (fields.Count == 0)
            return body;

        var json = JsonNode.Parse(body) as JsonObject ?? throw new InvalidOperationException("A create body is not a JSON object.");
        var target = json;
        if (string.Equals(kind, "connection", StringComparison.Ordinal))
        {
            if (json["configuration"] is not JsonObject configuration)
            {
                configuration = [];
                json["configuration"] = configuration;
            }

            target = configuration;
        }

        foreach (var field in fields)
            target[field.Key] = field.Value;
        return json.ToJsonString();
    }

    // What a connection must state depends on the connection types and the secret store of the host, so the run supplies the body.
    internal static string Connection(string name, string? description)
    {
        var path = ScenarioHost.Required(ConnectionBodyVariable);
        var body = JsonNode.Parse(File.ReadAllText(path)) as JsonObject
            ?? throw new InvalidOperationException($"The file named by {ConnectionBodyVariable} does not hold a JSON object.");
        body["name"] = name;

        // Nothing defaults the discovery option (Connections-20001): the run's body states the one its connection type offers, or the run is wrong.
        if (body["schemaDiscovery"] is not JsonValue { } option || !option.TryGetValue<string>(out var offered) || offered.Length == 0)
            throw new InvalidOperationException($"The file named by {ConnectionBodyVariable} states no schemaDiscovery: the create route takes the name of a discovery option its connection type offers and states no default.");

        // The person who creates the connection is not a platform administrator, so the body names no secret (CredentialReferenceReserved): it lists the credential fields it sends
        // with no value, and each connection gets a login of its own that nothing opens, stored by the server as it stores any caller's credentials.
        if (body["credentials"] is JsonObject credentials)
        {
            foreach (var field in credentials.Select(pair => pair.Key).ToList())
                credentials[field] = Guid.NewGuid().ToString("N");
        }

        // The create request has no description of its own: it is a member of the connection's configuration (FDW-8397).
        if (body["configuration"] is not JsonObject configuration)
        {
            configuration = [];
            body["configuration"] = configuration;
        }

        configuration["description"] = description;
        return body.ToJsonString();
    }
}
