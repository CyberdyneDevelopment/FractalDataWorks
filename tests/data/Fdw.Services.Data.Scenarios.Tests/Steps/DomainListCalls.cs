using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>The calls the domain list search steps and their after-scenario hook share.</summary>
internal static class DomainListCalls
{
    private const string Routes = "/api/v1";
    private const string TagVariable = "FDW_SCENARIO_TAG";
    private const string OrganizationVariable = "FDW_SCENARIO_ORGANIZATION";

    private static Guid? s_organization;

    internal static async Task<DomainThing> Make(
        ScenarioState state, DomainListState lists, DomainList list, string? displayName, string? description, string? parameterDescription,
        string? firstPart, CancellationToken cancellationToken)
    {
        var name = $"ScenarioList{Guid.NewGuid():N}"[..28];
        var (route, body) = list.Key switch
        {
            "pipelines" => ($"{Routes}/pipelines/graph", DomainListBodies.Pipeline(name, description, parameterDescription, await OrganizationId(state, cancellationToken).ConfigureAwait(false))),
            "scripts" => (list.Route, DomainListBodies.Script(name, description)),
            "webhooks" => (list.Route, DomainListBodies.Webhook(name, description, await StartedPipeline(state, lists, cancellationToken).ConfigureAwait(false))),
            "calculations" => (list.Route, DomainListBodies.Calculation(name, description)),
            "notifications" => (list.Route, DomainListBodies.Notification(name, description)),
            "notification rules" => (list.Route, DomainListBodies.NotificationRule(name, description)),
            "roles" => (list.Route, DomainListBodies.Role(name, displayName, description)),
            "identities" => ($"{list.Route}/client-credentials", DomainListBodies.Identity(name, description)),
            "secret managers" => (list.Route, DomainListBodies.SecretManager(name, description)),
            _ => throw new InvalidOperationException($"The scenario cannot make a thing of the list '{list.Key}': it has no create route."),
        };

        var answer = await Send(state, list.Person, HttpMethod.Post, route, body, cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBeOneOf([200, 201], answer.Body);
        return new DomainThing(list, name, Identity(answer), description, parameterDescription, firstPart);
    }

    internal static async Task Describe(ScenarioState state, DomainListState lists, DomainThing thing, string description, CancellationToken cancellationToken)
    {
        // The status each change route answers by its own contract: the role route answers 204 with no body (UpdateRoleEndpointBase ends in Send.NoContentAsync).
        var (route, body, status) = thing.List.Key switch
        {
            "pipelines" => ($"{thing.List.Route}/{thing.Name}/graph", DomainListBodies.Pipeline(thing.Name, description, thing.ParameterDescription, await OrganizationId(state, cancellationToken).ConfigureAwait(false)), 200),
            "scripts" => ($"{thing.List.Route}/{thing.Name}", DomainListBodies.Script(thing.Name, description), 200),
            "webhooks" => ($"{thing.List.Route}/{thing.Name}", DomainListBodies.Webhook(thing.Name, description, lists.StartedPipelines[^1]), 200),
            "calculations" => ($"{thing.List.Route}/{Required(thing)}", (object)new { description }, 200),
            "roles" => ($"{thing.List.Route}/{thing.Name}", new { description }, 204),
            _ => throw new InvalidOperationException($"The scenario cannot change a description of the list '{thing.List.Key}': it has no change route."),
        };

        var answer = await Send(state, thing.List.Person, HttpMethod.Patch, route, body, cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBe(status, answer.Body);
    }

    // The notification rules and the identities have no delete route: what a scenario made of them stays, switched off or unused. A secret manager's delete is a soft delete:
    // its row and its description rows stay, marked deleted, so each scenario makes one under a name of its own.
    internal static async Task Remove(ScenarioState state, DomainThing thing, CancellationToken cancellationToken)
    {
        var address = thing.List.Key switch
        {
            "pipelines" or "scripts" or "webhooks" or "notifications" or "roles" or "secret managers" => $"{thing.List.Route}/{thing.Name}",
            "calculations" => $"{thing.List.Route}/{Required(thing)}",
            _ => null,
        };
        if (address is null)
            return;

        var answer = await Send(state, thing.List.Person, HttpMethod.Delete, address, null, cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBeOneOf([200, 204, 404], answer.Body);
    }

    internal static async Task RemovePipeline(ScenarioState state, string name, CancellationToken cancellationToken)
    {
        var answer = await Send(state, Permission.Lists, HttpMethod.Delete, $"{Routes}/pipelines/{name}", null, cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBeOneOf([200, 204, 404], answer.Body);
    }

    internal static async Task<Answer> Search(
        ScenarioState state, Permission person, DomainList list, string text, string? match, int? skip, int? take, bool total, string? tag,
        CancellationToken cancellationToken)
    {
        await DescriptionSearchCalls.SettledAfterReach(cancellationToken).ConfigureAwait(false);
        var url = $"{await RouteOf(state, list, cancellationToken).ConfigureAwait(false)}?q={Uri.EscapeDataString(text)}";
        if (match is not null)
            url += $"&match={Uri.EscapeDataString(match)}";
        if (skip is { } from)
            url += $"&skip={from}";
        if (take is { } most)
            url += $"&take={most}";
        if (total)
            url += "&total=true";
        if (tag is not null)
            url += $"&tag={Uri.EscapeDataString(tag)}";
        return await state.SendAsAsync(person, HttpMethod.Get, url, null, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Asks a list for what it holds, with no search (FDW-8147).</summary>
    internal static async Task<Answer> List(ScenarioState state, Permission person, DomainList list, CancellationToken cancellationToken)
    {
        await DescriptionSearchCalls.SettledAfterReach(cancellationToken).ConfigureAwait(false);
        return await state.SendAsAsync(person, HttpMethod.Get, await RouteOf(state, list, cancellationToken).ConfigureAwait(false), null, cancellationToken).ConfigureAwait(false);
    }

    // A list's route, with the scenario organization's id where the route takes one.
    private static async Task<string> RouteOf(ScenarioState state, DomainList list, CancellationToken cancellationToken) =>
        list.Route.Contains(DomainList.OrganizationPart, StringComparison.Ordinal)
            ? list.Route.Replace(DomainList.OrganizationPart, (await OrganizationId(state, cancellationToken).ConfigureAwait(false)).ToString("D"), StringComparison.Ordinal)
            : list.Route;

    // The scenario organization, found by the slug FDW_SCENARIO_ORGANIZATION states, as the lists person (who holds organizations:read): a seeded
    // organization's id is made anew by each rebuild of the database, its slug is not. Found once for the run.
    internal static async Task<Guid> OrganizationId(ScenarioState state, CancellationToken cancellationToken)
    {
        if (s_organization is { } known)
            return known;

        var slug = ScenarioHost.Required(OrganizationVariable);
        for (var skip = 0; ; )
        {
            var answer = await state.SendAsAsync(Permission.Lists, HttpMethod.Get, $"{Routes}/organizations?skip={skip}&take=100", null, cancellationToken).ConfigureAwait(false);
            answer.Status.ShouldBe(200, answer.Body);
            using var page = answer.Json();
            var items = page.RootElement.GetProperty("items").EnumerateArray().ToList();
            if (items.FirstOrDefault(item => string.Equals(item.GetProperty("slug").GetString(), slug, StringComparison.Ordinal)) is { ValueKind: JsonValueKind.Object } found)
            {
                s_organization = found.GetProperty("id").GetGuid();
                return s_organization.Value;
            }

            if (items.Count == 0 || !page.RootElement.GetProperty("hasMore").GetBoolean())
                throw new InvalidOperationException($"The lists person's tenant has no organization with the slug '{slug}' that {OrganizationVariable} states.");

            skip += items.Count;
        }
    }

    // Links the fixture tag to a thing, which is found by its name for its identity.
    internal static async Task Tag(ScenarioState state, DomainListState lists, DomainThing thing, CancellationToken cancellationToken)
    {
        var kind = thing.List.TaggedKind ?? throw new InvalidOperationException($"The list '{thing.List.Key}' takes no tag in the scenarios.");
        var found = await Search(state, Permission.Lists, thing.List, thing.Name, "exact", null, null, false, null, cancellationToken).ConfigureAwait(false);
        found.Status.ShouldBe(200, found.Body);
        using var json = found.Json();
        var id = json.RootElement.GetProperty("items")[0].GetProperty("id").GetString()!;

        var linked = await Send(state, Permission.Lists, HttpMethod.Post, TagLink(kind, id), new { }, cancellationToken).ConfigureAwait(false);
        linked.Status.ShouldBeOneOf([200, 201, 204], linked.Body);
        lists.TagLinks.Add((kind, id));
    }

    internal static async Task Untag(ScenarioState state, string kind, string thingId, CancellationToken cancellationToken)
    {
        var answer = await Send(state, Permission.Lists, HttpMethod.Delete, TagLink(kind, thingId), null, cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBeOneOf([200, 204, 404], answer.Body);
    }

    internal static string FixtureTag => ScenarioHost.Required(TagVariable);

    private static string TagLink(string kind, string thingId) => $"{Routes}/tags/{Uri.EscapeDataString(FixtureTag)}/things/{kind}/{thingId}";

    // A webhook starts a pipeline, so one is made for it and removed after it.
    private static async Task<string> StartedPipeline(ScenarioState state, DomainListState lists, CancellationToken cancellationToken)
    {
        var name = $"ScenarioStarted{Guid.NewGuid():N}"[..28];
        var answer = await Send(state, Permission.Lists, HttpMethod.Post, $"{Routes}/pipelines/graph", DomainListBodies.Pipeline(name, null, null, await OrganizationId(state, cancellationToken).ConfigureAwait(false)), cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBeOneOf([200, 201], answer.Body);
        lists.StartedPipelines.Add(name);
        return name;
    }

    private static Task<Answer> Send(ScenarioState state, Permission person, HttpMethod method, string route, object? body, CancellationToken cancellationToken) =>
        state.SendAsAsync(person, method, route, body is null ? null : JsonSerializer.Serialize(body), cancellationToken);

    private static string? Identity(Answer answer)
    {
        if (string.IsNullOrWhiteSpace(answer.Body))
            return null;

        using var json = answer.Json();
        return json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty("id", out var id) ? id.GetString() : null;
    }

    private static string Required(DomainThing thing) =>
        thing.Id ?? throw new InvalidOperationException($"The create route answered no identity for '{thing.Name}', and its route needs one.");
}
