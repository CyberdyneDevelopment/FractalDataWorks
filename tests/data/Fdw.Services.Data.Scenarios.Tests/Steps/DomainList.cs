using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>
/// One domain list the scenarios search: its route, where its answer holds the listed things, the field that tells one listed thing from another, and the
/// kind its tags are linked under when it takes <c>?tag=</c>.
/// </summary>
internal sealed class DomainList
{
    // Where a list answers its things: a page's items, a paginated answer's items, the roles of an organization, or the answer itself.
    private const string PageItems = "items";

    private static readonly Dictionary<string, DomainList> Lists = new(StringComparer.Ordinal)
    {
        ["pipelines"] = new("pipelines", "pipelines", "Pipeline", PageItems, "name"),
        ["scripts"] = new("scripts", "scripts", null, PageItems, "name"),
        ["webhooks"] = new("webhooks", "webhooks", null, PageItems, "name"),
        ["calculations"] = new("calculations", "calculation-entities", "Calculation", PageItems, "name"),
        ["notifications"] = new("notifications", "notifications", null, PageItems, "name"),
        ["notification rules"] = new("notification rules", "notifications/rules", null, PageItems, "name"),
        ["roles"] = new("roles", "roles", null, PageItems, "name"),
        ["permissions"] = new("permissions", "permissions", null, PageItems, "name"),
        ["identities"] = new("identities", "identities", null, PageItems, "name") { StatesSecretReference = true },
        ["schedules"] = new("schedules", "schedules", null, PageItems, "name"),
        ["tags"] = new("tags", "tags", null, PageItems, "name"),
        ["notification lists"] = new("notification lists", "notifications/lists", null, PageItems, "name"),
        ["server settings"] = new("server settings", "settings/server", null, PageItems, "settingName"),
        ["themes"] = new("themes", "themes", null, PageItems, "name"),
        ["secret managers"] = new("secret managers", "secret-managers", null, PageItems, "name") { ReadByPlatformAdministrator = true },
        ["authentication flows"] = new("authentication flows", "auth/flows", null, null, "name"),
        ["organization roles"] = new("organization roles", "organizations/{organization}/roles", null, "roles", "name"),
        ["quality rules"] = new("quality rules", "quality/rules", null, null, "id"),
        ["annotations"] = new("annotations", "catalog/datasets/{FDW_SCENARIO_ANNOTATED_DATA_SET}/annotations", null, null, "dataSetName"),
        ["categories"] = new("categories", "categories", null, "categories", "name") { ChildrenAt = "children" },
        ["escalation policies"] = new("escalation policies", "escalation/policies", null, null, "name"),
    };

    private readonly string _route;

    private DomainList(string key, string route, string? taggedKind, string? itemsAt, string keyProperty)
    {
        Key = key;
        _route = route;
        TaggedKind = taggedKind;
        ItemsAt = itemsAt;
        KeyProperty = keyProperty;
    }

    /// <summary>The word the scenarios call the list.</summary>
    internal string Key { get; }

    /// <summary>The list's route, with any part the run states (an organization, a data set) put in.</summary>
    internal string Route => $"/api/v1/{Stated(_route)}";

    /// <summary>The kind a tag is linked to a thing under; null for a list with no tags in the scenarios.</summary>
    internal string? TaggedKind { get; }

    /// <summary>The member of the answer that holds the listed things; null when the answer is the list itself.</summary>
    internal string? ItemsAt { get; }

    /// <summary>Gets whether the answer is the list itself, an array, and not an object that holds the listed things in a member.</summary>
    internal bool AnswersTheListItself => ItemsAt is null;

    /// <summary>The field of a listed thing that tells it from the others.</summary>
    internal string KeyProperty { get; }

    /// <summary>
    /// Gets whether only a platform administrator reads this list: the secret manager list asks <c>system:admin</c>, which no permission grants, so its
    /// scenarios read it as <see cref="Permission.Secrets"/> (FDW-8147).
    /// </summary>
    internal bool ReadByPlatformAdministrator { get; private init; }

    /// <summary>
    /// Gets whether a thing of this list states the secret it reads, which only a platform administrator states (FDW-9223: SECRETMANAGER-20002 refuses any other caller), so a
    /// platform administrator makes, changes and searches its things. The thing is written in the tenant the administrator acts in, the global tenant, and the list answers
    /// the things of the tenants its caller reaches (FDW-9266), so the lists person, who acts in the scenario tenant, does not reach it.
    /// </summary>
    internal bool StatesSecretReference { get; private init; }

    /// <summary>
    /// The person who makes, changes, removes and searches this list's things: the secrets person for a list only a platform administrator reads and for a list whose things state
    /// a secret reference, the lists person for the others.
    /// </summary>
    internal Permission Person => ReadByPlatformAdministrator || StatesSecretReference ? Permission.Secrets : Permission.Lists;

    /// <summary>The member of a listed thing that holds the things under it, for a list that answers a tree; null for a flat list.</summary>
    internal string? ChildrenAt { get; private init; }

    /// <summary>The end of an environment variable that states something of this list, such as <c>NOTIFICATION_RULES</c>.</summary>
    internal string Variable => Key.Replace(' ', '_').ToUpperInvariant();

    /// <summary>The things an answer of this list holds.</summary>
    /// <param name="root">The answer.</param>
    /// <returns>The listed things.</returns>
    internal IEnumerable<JsonElement> Items(JsonElement root) =>
        Flattened((ItemsAt is null ? root : root.GetProperty(ItemsAt)).EnumerateArray());

    // A tree's things at every depth, each before the things under it; a flat list's things as they are.
    private IEnumerable<JsonElement> Flattened(IEnumerable<JsonElement> items) => ChildrenAt is not { } children
        ? items
        : items.SelectMany(item => (IEnumerable<JsonElement>)[item, .. Flattened(item.GetProperty(children).EnumerateArray())]);

    /// <summary>The value that tells a listed thing from the others.</summary>
    /// <param name="item">A listed thing.</param>
    /// <returns>Its key, as text.</returns>
    internal string KeyOf(JsonElement item) => item.GetProperty(KeyProperty).ToString();

    internal static DomainList Of(string key) => Lists.TryGetValue(key, out var list)
        ? list
        : throw new InvalidOperationException($"The scenario asks for the list '{key}', which this run does not know.");

    /// <summary>The part of a route that the calls put the scenario organization's id in, found from its slug (FDW-8147).</summary>
    internal const string OrganizationPart = "{organization}";

    // A part of the route in braces that names an environment variable is that variable's value; the organization part is left for the calls to fill.
    private static string Stated(string route) => string.Join('/', route.Split('/').Select(part =>
        part.StartsWith("{FDW_", StringComparison.Ordinal) && part.EndsWith('}') ? Uri.EscapeDataString(ScenarioHost.Required(part[1..^1])) : part));
}
