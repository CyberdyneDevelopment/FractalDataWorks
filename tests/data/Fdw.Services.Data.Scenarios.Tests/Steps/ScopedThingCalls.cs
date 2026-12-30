using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>The calls the scope steps and their after-scenario hook share (FDW-10001).</summary>
internal static class ScopedThingCalls
{
    /// <summary>Makes a thing of a kind; an organization makes it that organization's. A pipeline always belongs to one: the scenario organization when none is stated here.</summary>
    internal static Task<ScopedThing> Make(ScenarioState state, ScopedKind kind, string name, Guid? organizationId, CancellationToken cancellationToken) =>
        Make(state, kind, name, organizationId, null, cancellationToken);

    /// <summary>Makes a data set or a pipeline that a workspace owns. The connection route takes no owning workspace.</summary>
    internal static Task<ScopedThing> MakeOwned(ScenarioState state, ScopedKind kind, string name, string workspace, CancellationToken cancellationToken) =>
        Make(state, kind, name, null, workspace, cancellationToken);

    private static async Task<ScopedThing> Make(
        ScenarioState state, ScopedKind kind, string name, Guid? organizationId, string? workspace, CancellationToken cancellationToken)
    {
        var body = kind.Word switch
        {
            "data set" => DataSet(name, organizationId),
            "connection" => Connection(name, organizationId),
            _ => JsonSerializer.Serialize(DomainListBodies.Pipeline(
                name, null, null, organizationId is { } stated ? stated : await DomainListCalls.OrganizationId(state, cancellationToken).ConfigureAwait(false))),
        };
        if (workspace is not null)
        {
            var owned = JsonNode.Parse(body)!.AsObject();
            owned["owningWorkspace"] = workspace;
            body = owned.ToJsonString();
        }

        var created = await state.SendAsAsync(kind.Person, HttpMethod.Post, kind.CreateRoute, body, cancellationToken).ConfigureAwait(false);
        created.Status.ShouldBe(201, created.Body);

        return new ScopedThing(kind, name, await Id(state, kind, name, cancellationToken).ConfigureAwait(false));
    }

    // The id comes from the list, on the host that made the thing: the API has no GET of one pipeline.
    private static async Task<Guid> Id(ScenarioState state, ScopedKind kind, string name, CancellationToken cancellationToken)
    {
        var answer = await List(state, kind, new Dictionary<string, string>(StringComparer.Ordinal) { ["q"] = name }, cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
        using var json = answer.Json();
        return json.RootElement.GetProperty("items").EnumerateArray()
            .Where(item => string.Equals(item.GetProperty("name").GetString(), name, StringComparison.Ordinal))
            .Select(item => item.GetProperty("id").GetGuid())
            .ToArray()
            .ShouldHaveSingleItem(answer.Body);
    }

    /// <summary>Deletes a thing.</summary>
    internal static async Task Remove(ScenarioState state, ScopedThing thing, CancellationToken cancellationToken)
    {
        var answer = await state.SendAsAsync(thing.Kind.Person, HttpMethod.Delete, $"{thing.Kind.Route}/{thing.Name}", null, cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBeOneOf([200, 204], answer.Body);
    }

    /// <summary>Asks for a thing to be put in an app or taken out; <paramref name="enabled"/> null sends a body that does not say which.</summary>
    internal static Task<Answer> SetApp(
        ScenarioState state, Permission person, ScopedThing thing, string app, bool? enabled, CancellationToken cancellationToken) =>
        state.SendAsAsync(
            person, HttpMethod.Patch, $"{thing.Kind.Route}/{thing.Name}/apps/{Uri.EscapeDataString(app)}",
            enabled is { } stated ? JsonSerializer.Serialize(new { enabled = stated }) : "{}", cancellationToken);

    /// <summary>Asks for the apps of the thing of a kind that has a name.</summary>
    internal static Task<Answer> Apps(ScenarioState state, ScopedKind kind, string name, CancellationToken cancellationToken) =>
        state.SendAsAsync(kind.Person, HttpMethod.Get, $"{kind.Route}/{name}/apps", null, cancellationToken);

    /// <summary>Asks for the list of a kind with the stated selections.</summary>
    internal static Task<Answer> List(ScenarioState state, ScopedKind kind, IReadOnlyDictionary<string, string> selections, CancellationToken cancellationToken) =>
        state.SendAsAsync(
            kind.Person, HttpMethod.Get, $"{kind.Route}?{string.Join('&', selections.Select(pair => $"{pair.Key}={Uri.EscapeDataString(pair.Value)}"))}", null, cancellationToken);

    /// <summary>
    /// Checks that the list with the stated selections holds the thing, or does not. The list is asked for that one thing's id as well, so the page is never too short to show it.
    /// The host that made the change answers at once; another host's list is asked a second time once its cache-change poll is due.
    /// </summary>
    internal static async Task ShouldList(
        ScenarioState state, ScopedThing thing, IReadOnlyDictionary<string, string> selections, bool held, CancellationToken cancellationToken)
    {
        var asked = new Dictionary<string, string>(selections, StringComparer.Ordinal) { ["id"] = thing.Id.ToString("D") };
        var (holds, body) = await Holds(state, thing, asked, cancellationToken).ConfigureAwait(false);
        if (holds != held && thing.Kind.ListedByAnotherHost)
        {
            await Task.Delay(Settle(), cancellationToken).ConfigureAwait(false);
            (holds, body) = await Holds(state, thing, asked, cancellationToken).ConfigureAwait(false);
        }

        holds.ShouldBe(held, $"The {thing.Kind.Word} {thing.Name} ({thing.Id:D}) with {string.Join(", ", selections)}: {body}");
    }

    private static async Task<(bool Holds, string Body)> Holds(
        ScenarioState state, ScopedThing thing, IReadOnlyDictionary<string, string> selections, CancellationToken cancellationToken)
    {
        var answer = await List(state, thing.Kind, selections, cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
        using var json = answer.Json();

        // A list that fails after its first byte is a 200 that carries its error, and an empty page of that kind is no answer to the question.
        if (json.RootElement.TryGetProperty("error", out var error))
            error.ValueKind.ShouldBe(JsonValueKind.Null, answer.Body);
        return (json.RootElement.GetProperty("items").EnumerateArray().Any(item => item.GetProperty("id").GetGuid() == thing.Id), answer.Body);
    }

    /// <summary>How long another host may answer from its cache after a change: the time stated for its cache-change poll.</summary>
    internal static TimeSpan Settle()
    {
        var stated = ScenarioHost.Required(DescriptionSearchCalls.SettleVariable);
        return int.TryParse(stated, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) && seconds > 0
            ? TimeSpan.FromSeconds(seconds)
            : throw new InvalidOperationException($"{DescriptionSearchCalls.SettleVariable} must be a whole number of seconds above zero, and is '{stated}'.");
    }

    private static string DataSet(string name, Guid? organizationId)
    {
        var body = JsonSerializer.SerializeToNode(new
        {
            name,
            version = "1.0",
            fields = new[] { DataSetKindBodies.OrdersFieldBody() },
            keyFields = new[] { DataSetKindBodies.OrdersKeyBody() },
            sources = new[] { DataSetKindBodies.Orders() },
        })!.AsObject();
        if (organizationId is { } owner)
            body["owner"] = new JsonObject { ["kind"] = "Organization", ["id"] = owner };
        return body.ToJsonString();
    }

    private static string Connection(string name, Guid? organizationId)
    {
        var body = JsonNode.Parse(ConfigurationListCalls.Connection(name, null))!.AsObject();
        if (organizationId is { } owner)
            body["organizationId"] = owner;
        return body.ToJsonString();
    }
}
