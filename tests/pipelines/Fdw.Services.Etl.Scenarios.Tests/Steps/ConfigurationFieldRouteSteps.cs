using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>
/// The steps of ConfigurationFieldsOnAHost.feature (FDW-9675): a body built from nothing but what GET /evaluations/types and GET /policies/types answer for a type.
/// Each required field gets a value by what the field says it is (a choice takes one of its choices; a list takes one value; a list of objects takes one object built
/// from the fields it lists; a number, text, true or false, date or time takes a sample of its value type), and the scenario states over that only what no sample can
/// know: a time zone that exists, a limit source that needs its limits, the Id of an item the scenario made. The made item is read back and each member it was made
/// with must be there. Everything made is kept on the scenario state, which removes it at its end.
/// </summary>
[Binding]
internal sealed class ConfigurationFieldRouteSteps(ScenarioState state)
{
    // A sample for each value type a field reports; a fresh node for each use, since a node has one parent.
    private static readonly Dictionary<string, Func<JsonNode>> Samples = new(StringComparer.Ordinal)
    {
        ["Int32"] = () => JsonValue.Create(1),
        ["Int64"] = () => JsonValue.Create(1L),
        ["Double"] = () => JsonValue.Create(1.5),
        ["Boolean"] = () => JsonValue.Create(true),
        ["String"] = () => JsonValue.Create("sample"),
        ["DateTimeOffset"] = () => JsonValue.Create("2026-12-08T09:00:00+00:00"),
        ["TimeOnly"] = () => JsonValue.Create("09:00:00"),
    };

    private readonly Dictionary<string, JsonElement> _types = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Made> _made = new(StringComparer.Ordinal);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [When("the types routes are read")]
    public async Task WhenTheTypesRoutesAreRead()
    {
        foreach (var (domain, route) in new[] { ("evaluation", "/evaluations/types"), ("policy", "/policies/types") })
        {
            var answer = await state.ExpectAsync(HttpMethod.Get, route, null, [200], Cancel).ConfigureAwait(false);
            using var read = answer.Json();
            _types[domain] = read.RootElement.Clone();
        }
    }

    [Then("the {word} type {string} answers its field {string} as a {string}")]
    public void ThenTheFieldIsOfTheKind(string domain, string type, string path, string kind) =>
        Assert.Equal(kind, Field(domain, type, path).GetProperty("kind").GetString());

    [Then("the {word} type {string} answers its field {string} with isList {word}")]
    public void ThenTheFieldIsAList(string domain, string type, string path, string isList) =>
        Assert.Equal(bool.Parse(isList), Field(domain, type, path).GetProperty("isList").GetBoolean());

    [Then("the {word} type {string} answers its field {string} as pointing at {string} on {string} of the types {string}")]
    public void ThenTheFieldPoints(string domain, string type, string path, string target, string route, string types)
    {
        var reference = Field(domain, type, path).GetProperty("reference");
        Assert.Equal(target, reference.GetProperty("domain").GetString());
        Assert.Equal(route, reference.GetProperty("route").GetString());
        Assert.Equal(
            types.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries),
            reference.GetProperty("types").EnumerateArray().Select(item => item.GetString()!).ToArray());
    }

    [Given("a {string} {word} {string} is made from the fields its type reports, with these members stated over them:")]
    [When("a {string} {word} {string} is made from the fields its type reports, with these members stated over them:")]
    public async Task WhenMadeFromItsFields(string type, string domain, string alias, string stated)
    {
        if (_types.Count == 0)
        {
            await WhenTheTypesRoutesAreRead().ConfigureAwait(false);
        }

        using var over = JsonDocument.Parse(stated);
        var described = Type(domain, type);
        var configuration = await Build(
            described.GetProperty("configurationFields"), string.Empty,
            over.RootElement.EnumerateObject().ToDictionary(member => member.Name, member => Resolved(member.Value), StringComparer.Ordinal)).ConfigureAwait(false);
        var name = $"scn-{alias}-{state.Suffix}";
        var answer = string.Equals(domain, "policy", StringComparison.Ordinal)
            ? await state.SendAsync(HttpMethod.Post, "/policies", new { name, type, configuration }, Cancel).ConfigureAwait(false)
            : await state.SendAsync(HttpMethod.Post, "/evaluations", await EvaluationBody(name, type, described, configuration).ConfigureAwait(false), Cancel).ConfigureAwait(false);
        Assert.True(answer.Status is 200 or 201, $"The {domain} was not made from the fields its type reports: {answer.Status}: {answer.Body}");
        if (string.Equals(domain, "policy", StringComparison.Ordinal))
        {
            using var created = answer.Json();
            var id = created.RootElement.GetProperty("id").GetGuid();
            state.Policies.Add(id);
            _made[alias] = new Made(domain, id, name, configuration);
        }
        else
        {
            state.Evaluations[alias] = name;
            _made[alias] = new Made(domain, await EvaluationId(name).ConfigureAwait(false), name, configuration);
        }
    }

    [Then("the made {string} reads back with each member it was made with")]
    public async Task ThenItReadsBack(string alias)
    {
        var made = _made.TryGetValue(alias, out var found) ? found : throw new InvalidOperationException($"The scenario made nothing as '{alias}'.");
        var route = string.Equals(made.Domain, "policy", StringComparison.Ordinal) ? $"/policies/{made.Id}" : $"/evaluations/{made.Name}";
        var answer = await state.ExpectAsync(HttpMethod.Get, route, null, [200], Cancel).ConfigureAwait(false);
        using var read = answer.Json();
        Assert.Empty(Missing("configuration", made.Configuration, read.RootElement.GetProperty("configuration")));
    }

    // What is stated over the sample is JSON; a string that names the host's notification channel, or an item the scenario made, is that item's value.
    private JsonNode? Resolved(JsonElement stated)
    {
        var node = JsonNode.Parse(stated.GetRawText());
        if (node is JsonValue value && value.TryGetValue<string>(out var text))
        {
            if (string.Equals(text, "$channel", StringComparison.Ordinal))
            {
                return JsonValue.Create(ScenarioHost.Required(ScenarioHost.ChannelVariable));
            }

            if (text.AsSpan().StartsWith('@') && _made.TryGetValue(text[1..], out var made))
            {
                return JsonValue.Create(made.Id.ToString());
            }
        }

        return node;
    }

    private JsonElement Type(string domain, string type) =>
        _types[domain].GetProperty("types").EnumerateArray().Single(item => string.Equals(item.GetProperty("name").GetString(), type, StringComparison.Ordinal));

    private JsonElement Field(string domain, string type, string path)
    {
        var parts = path.Split('.');
        var found = Named(Type(domain, type).GetProperty("configurationFields"), parts[0]);
        foreach (var part in parts.Skip(1))
        {
            found = Named(found.GetProperty("fields"), part);
        }

        return found;
    }

    private static JsonElement Named(JsonElement fields, string name) =>
        fields.EnumerateArray().Single(item => string.Equals(item.GetProperty("name").GetString(), name, StringComparison.Ordinal));

    // Each field the type requires, and each the scenario states, in the camel-case the routes use; a path names a field of an object by the fields that lead to it.
    private async Task<JsonObject> Build(JsonElement fields, string prefix, Dictionary<string, JsonNode?> stated)
    {
        var built = new JsonObject();
        foreach (var field in fields.EnumerateArray())
        {
            var name = field.GetProperty("name").GetString()!;
            var path = prefix + name;
            if (!field.GetProperty("isRequired").GetBoolean() && !stated.ContainsKey(path))
            {
                continue;
            }

            built[JsonNamingPolicy.CamelCase.ConvertName(name)] = stated.TryGetValue(path, out var over) ? over?.DeepClone() : await Sample(field, path, stated).ConfigureAwait(false);
        }

        return built;
    }

    private async Task<JsonNode> Sample(JsonElement field, string path, Dictionary<string, JsonNode?> stated)
    {
        var one = await Single(field, path, stated).ConfigureAwait(false);
        return field.GetProperty("isList").GetBoolean() ? new JsonArray(one) : one;
    }

    private async Task<JsonNode> Single(JsonElement field, string path, Dictionary<string, JsonNode?> stated)
    {
        var members = field.GetProperty("fields");
        if (members.GetArrayLength() > 0)
        {
            return await Build(members, path + ".", stated).ConfigureAwait(false);
        }

        if (field.TryGetProperty("reference", out var reference) && reference.ValueKind == JsonValueKind.Object)
        {
            return JsonValue.Create((await FirstItemOf(reference.GetProperty("route").GetString()!, path).ConfigureAwait(false)).ToString());
        }

        var choices = field.GetProperty("choices");
        if (choices.GetArrayLength() > 0)
        {
            return JsonValue.Create(choices[0].GetString()!);
        }

        var valueType = field.GetProperty("valueType").GetString()!;
        return Samples.TryGetValue(valueType, out var sample)
            ? sample()
            : throw new InvalidOperationException($"The route reports '{path}' as a {valueType}, which the scenario has no sample for: state it over the sample.");
    }

    private async Task<Guid> FirstItemOf(string route, string path)
    {
        var answer = await state.ExpectAsync(HttpMethod.Get, $"{route}?take=1", null, [200], Cancel).ConfigureAwait(false);
        using var page = answer.Json();
        var items = page.RootElement.GetProperty("items");
        return items.GetArrayLength() > 0
            ? items[0].GetProperty("id").GetGuid()
            : throw new InvalidOperationException($"'{path}' points at the items of {route}, which lists none: state the Id of an item the scenario made over the sample.");
    }

    // An evaluation needs a rule whose criteria name a value the type reports, and a policy that can act on what it judges: Continue acts on every subject.
    private async Task<object> EvaluationBody(string name, string type, JsonElement described, JsonObject configuration)
    {
        var judged = described.GetProperty("fields").EnumerateArray()
            .First(field => Samples.ContainsKey(field.GetProperty("valueType").GetString()!) && field.GetProperty("operators").GetArrayLength() > 0);
        var answer = await state.ExpectAsync(
            HttpMethod.Post, "/policies", new { name = $"{name}-continue", type = "Continue", configuration = new { } }, [200, 201], Cancel).ConfigureAwait(false);
        using var policy = answer.Json();
        var policyId = policy.RootElement.GetProperty("id").GetGuid();
        state.Policies.Add(policyId);
        return new
        {
            name,
            type,
            isEnabled = true,
            firesOnEntry = false,
            configuration,
            rules = new[]
            {
                new
                {
                    criteria = ScenarioBodies.Condition(
                        judged.GetProperty("name").GetString()!, judged.GetProperty("operators")[0].GetString()!, Samples[judged.GetProperty("valueType").GetString()!]()),
                    policyId,
                },
            },
        };
    }

    private async Task<Guid> EvaluationId(string name)
    {
        var answer = await state.ExpectAsync(HttpMethod.Get, $"/evaluations?q={state.Suffix}&take=100", null, [200], Cancel).ConfigureAwait(false);
        using var page = answer.Json();
        return page.RootElement.GetProperty("items").EnumerateArray()
            .Single(item => string.Equals(item.GetProperty("name").GetString(), name, StringComparison.Ordinal)).GetProperty("id").GetGuid();
    }

    // Each member the item was made with is in what is read back, with the same value; what the route adds (an Id of a child) is not asked about.
    private static List<string> Missing(string place, JsonNode? made, JsonElement read)
    {
        if (made is JsonObject members)
        {
            return [.. members.SelectMany(member =>
                read.ValueKind == JsonValueKind.Object && read.TryGetProperty(member.Key, out var value)
                    ? Missing($"{place}.{member.Key}", member.Value, value)
                    : [$"{place}.{member.Key} is not read back"])];
        }

        if (made is JsonArray items)
        {
            return read.ValueKind != JsonValueKind.Array || read.GetArrayLength() != items.Count
                ? [$"{place} reads back {read.GetRawText()}, not {items.ToJsonString()}"]
                : [.. items.SelectMany((item, index) => Missing($"{place}[{index}]", item, read[index]))];
        }

        return JsonNode.DeepEquals(made, JsonNode.Parse(read.GetRawText())) ? [] : [$"{place} reads back {read.GetRawText()}, not {made?.ToJsonString()}"];
    }

    private sealed record Made(string Domain, Guid Id, string Name, JsonObject Configuration);
}
