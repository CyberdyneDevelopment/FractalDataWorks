using System;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>
/// The steps of WorkspaceContentRoutes.feature (FDW-10672). The workspaces and the data store are the promotion scenarios' (PromotionState), so PromotionHooks removes them; the
/// templates are removed here.
/// </summary>
[Binding]
internal sealed class WorkspaceContentRouteSteps
{
    private const string Routes = "/api/v1";
    private const string EmptyBody = "{}";

    private readonly ScenarioState _state;
    private readonly PromotionState _promotion;
    private readonly string _template = $"ScenarioTemplate{Guid.NewGuid():N}"[..28];
    private bool _templateSaved;
    private string? _defaultWorkspace;
    private bool _sharedSaved;
    private string _shared = string.Empty;

    public WorkspaceContentRouteSteps(ScenarioState state, PromotionState promotion)
    {
        _state = state;
        _promotion = promotion;
    }

    [When("the person lists the types of item a workspace may hold")]
    public async Task ListItemTypes() => _state.Last = await Send(HttpMethod.Get, "/workspace-item-types?skip=0&take=100", null).ConfigureAwait(false);

    [Then("the types of item include {word}, which can be owned and promoted")]
    public void Includes(string itemType)
    {
        using var json = _state.Answered.Json();
        var listed = Items(json).SingleOrDefault(row => IsNamed(row, itemType));
        listed.ValueKind.ShouldBe(JsonValueKind.Object, _state.Answered.Body);
        listed.GetProperty("canBeOwned").GetBoolean().ShouldBeTrue(_state.Answered.Body);
        listed.GetProperty("canBePromoted").GetBoolean().ShouldBeTrue(_state.Answered.Body);
    }

    [Then("the types of item do not include {word}, which is part of a data store")]
    public void Excludes(string itemType)
    {
        using var json = _state.Answered.Json();
        Items(json).ShouldNotContain(row => IsNamed(row, itemType), _state.Answered.Body);
    }

    [When("the person removes the item type {word} from the source workspace")]
    public async Task RemoveItemType(string itemType) =>
        _state.Last = await Send(HttpMethod.Delete, $"{Source()}/item-types/{itemType}", null).ConfigureAwait(false);

    [When("the person allows the item type {word} in the source workspace")]
    public async Task AllowItemType(string itemType) =>
        _state.Last = await Send(HttpMethod.Post, $"{Source()}/item-types/{itemType}", EmptyBody).ConfigureAwait(false);

    [Then("the source workspace may hold the item type {word}")]
    public async Task Holds(string itemType) => (await SourceItemTypes().ConfigureAwait(false)).ShouldContain(itemType);

    [Then("the source workspace may not hold the item type {word}")]
    public async Task DoesNotHold(string itemType) => (await SourceItemTypes().ConfigureAwait(false)).ShouldNotContain(itemType);

    [When("the person lists the {word} items of the source workspace")]
    public async Task ListItems(string itemType) =>
        _state.Last = await Send(HttpMethod.Get, $"{Source()}/items/{itemType}?skip=0&take=100", null).ConfigureAwait(false);

    [Given("the default workspace that the seeds made for the organization, whose id is not a UUIDv7")]
    public async Task DefaultWorkspace()
    {
        var id = await DefaultWorkspaceId(await DomainListCalls.OrganizationId(_state, CancellationToken.None).ConfigureAwait(false)).ConfigureAwait(false);
        id.Version.ShouldNotBe(7, "The seeds made this workspace's id a UUIDv7, so the scenario would not show that another id is accepted.");
        var answer = await Send(HttpMethod.Get, $"/workspaces?id={id:D}&skip=0&take=1", null).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
        using var json = answer.Json();
        _defaultWorkspace = Items(json).ShouldHaveSingleItem(answer.Body).GetProperty("name").GetString();
    }

    [When("the person lists the {word} items of the default workspace")]
    public async Task ListDefaultItems(string itemType)
    {
        var name = _defaultWorkspace ?? throw new InvalidOperationException("The scenario lists the default workspace's items before it found the workspace.");
        _state.Last = await Send(HttpMethod.Get, $"/workspaces/{Uri.EscapeDataString(name)}/items/{itemType}?skip=0&take=100", null).ConfigureAwait(false);
    }

    [Then("the only item listed is the data store")]
    public void ListsTheStore()
    {
        var store = _promotion.Store ?? throw new InvalidOperationException("The scenario looks for the data store before it made one.");
        using var json = _state.Answered.Json();
        var item = Items(json).ShouldHaveSingleItem(_state.Answered.Body);
        item.GetProperty("id").GetGuid().ShouldBe(store.Id, _state.Answered.Body);
        item.GetProperty("name").GetString().ShouldBe(store.Name);
        item.GetProperty("itemType").GetString().ShouldBe(store.Kind);
        item.GetProperty("mayManage").GetBoolean().ShouldBeTrue(_state.Answered.Body);
    }

    [Then("no item is listed")]
    public void ListsNothing()
    {
        using var json = _state.Answered.Json();
        Items(json).ShouldBeEmpty(_state.Answered.Body);
    }

    [When("the person saves the role {word} of the source workspace, which may view and read {word} items")]
    public Task SaveReader(string role, string itemType) => SaveRole(role, itemType, true);

    [When("the person saves the role {word} of the source workspace, which may view {word} items")]
    public Task SaveViewer(string role, string itemType) => SaveRole(role, itemType, false);

    [Then("the role {word} of the source workspace has the rights {string}")]
    public async Task HasRights(string role, string rights)
    {
        using var workspace = await ReadSource().ConfigureAwait(false);
        string.Join("; ", RightsOf(workspace.RootElement, role)).ShouldBe(rights);
    }

    [When("the person deletes the role {word} of the source workspace")]
    public async Task DeleteRole(string role) => _state.Last = await Send(HttpMethod.Delete, $"{Source()}/roles/{role}", null).ConfigureAwait(false);

    [Then("the source workspace has no role {word}")]
    public async Task HasNoRole(string role)
    {
        using var workspace = await ReadSource().ConfigureAwait(false);
        workspace.RootElement.GetProperty("roles").EnumerateArray().ShouldNotContain(row => IsNamed(row, role));
    }

    // The shared one is made in the global tenant under the name the tenant administrator then uses, so no seeded template changes while other scenarios make workspaces from it.
    [Given("a shared workspace template that holds the item type {word}")]
    public async Task MakeShared(string itemType)
    {
        var answer = await SaveTemplateAs(Permission.Secrets, itemType).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
        _sharedSaved = true;
        _shared = await ReadShared().ConfigureAwait(false);
    }

    [When("a tenant administrator saves a workspace template that holds the item type {word}")]
    public async Task SaveTemplate(string itemType)
    {
        _state.Last = await SaveTemplateAs(Permission.TenantAdministrator, itemType).ConfigureAwait(false);
        _templateSaved |= _state.Last.Status == 200;
    }

    [Then("the templates list it as the tenant's own, with the item type {word}")]
    public Task TemplateListed(string itemType) => Listed(itemType, true);

    [Given("the templates list it as a shared one, with the item type {word}")]
    [Then("the templates list it as a shared one, with the item type {word}")]
    public Task SharedListed(string itemType) => Listed(itemType, false);

    [Then("the shared workspace template is unchanged")]
    public async Task SharedUnchanged() => (await ReadShared().ConfigureAwait(false)).ShouldBe(_shared);

    [When("a tenant administrator deletes the workspace template")]
    public async Task DeleteTemplate()
    {
        _state.Last = await DeleteTemplateAs(Permission.TenantAdministrator).ConfigureAwait(false);
        _templateSaved &= _state.Last.Status != 204;
    }

    [Then("the templates do not list it")]
    public async Task TemplateGone()
    {
        using var templates = await ReadTemplates(Permission.TenantAdministrator).ConfigureAwait(false);
        Items(templates).ShouldNotContain(row => IsNamed(row, _template));
    }

    [AfterScenario]
    public async Task RemoveTheTemplate()
    {
        // Both are asked before either is judged, so a refusal of the first does not leave the second behind.
        var own = _templateSaved ? await DeleteTemplateAs(Permission.TenantAdministrator).ConfigureAwait(false) : null;
        var shared = _sharedSaved ? await DeleteTemplateAs(Permission.Secrets).ConfigureAwait(false) : null;
        if (own is not null) own.Status.ShouldBe(204, own.Body);
        if (shared is not null) shared.Status.ShouldBe(204, shared.Body);
    }

    private static object Right(string itemType, bool mayRead) => new { itemType, mayView = true, mayRead, mayAdd = false, mayManage = false };

    private static JsonElement.ArrayEnumerator Items(JsonDocument page) => page.RootElement.GetProperty("items").EnumerateArray();

    private static bool IsNamed(JsonElement row, string name) => string.Equals(row.GetProperty("name").GetString(), name, StringComparison.Ordinal);

    private static string[] RightsOf(JsonElement holder, string role) =>
        [.. holder.GetProperty("roles").EnumerateArray().Single(row => IsNamed(row, role)).GetProperty("rights").EnumerateArray().Select(Text)];

    // "DataSet: view, read"
    private static string Text(JsonElement right) => string.Concat(
        right.GetProperty("itemType").GetString(), ": ",
        string.Join(", ", new[] { ("mayView", "view"), ("mayRead", "read"), ("mayAdd", "add"), ("mayManage", "manage") }
            .Where(known => right.GetProperty(known.Item1).GetBoolean())
            .Select(known => known.Item2)));

    private async Task SaveRole(string role, string itemType, bool mayRead) => _state.Last = await Send(
        HttpMethod.Post,
        $"{Source()}/roles",
        JsonSerializer.Serialize(new { role, rank = 5, mayChangeWorkspace = false, mayManageMembers = false, rights = new[] { Right(itemType, mayRead) } })).ConfigureAwait(false);

    // The lists person reads the organizations: it holds organizations:read.
    private async Task<Guid> DefaultWorkspaceId(Guid organizationId)
    {
        for (var skip = 0; ; skip += 100)
        {
            var answer = await _state.SendAsAsync(
                Permission.Lists, HttpMethod.Get, $"{Routes}/organizations?skip={skip}&take=100", null, CancellationToken.None).ConfigureAwait(false);
            answer.Status.ShouldBe(200, answer.Body);
            using var page = answer.Json();
            var found = Items(page).SingleOrDefault(row => row.GetProperty("id").GetGuid() == organizationId);
            if (found.ValueKind == JsonValueKind.Object)
                return found.GetProperty("defaultWorkspaceId").GetGuid();

            if (!page.RootElement.GetProperty("hasMore").GetBoolean())
                throw new InvalidOperationException($"The list of organizations does not hold the organization {organizationId:D}.");
        }
    }

    private async Task<string[]> SourceItemTypes()
    {
        using var workspace = await ReadSource().ConfigureAwait(false);
        return [.. workspace.RootElement.GetProperty("itemTypes").EnumerateArray().Select(row => row.GetString() ?? string.Empty)];
    }

    private async Task<JsonDocument> ReadSource()
    {
        var answer = await Send(HttpMethod.Get, Source(), null).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
        return answer.Json();
    }

    private async Task Listed(string itemType, bool isOwn)
    {
        using var templates = await ReadTemplates(Permission.TenantAdministrator).ConfigureAwait(false);
        var template = Items(templates).Single(row => IsNamed(row, _template));
        template.GetProperty("isOwn").GetBoolean().ShouldBe(isOwn);
        template.GetProperty("itemTypes").EnumerateArray().Select(row => row.GetString()).ShouldBe([itemType]);
        RightsOf(template, "Reviewer").ShouldBe([$"{itemType}: view, read"]);
    }

    // The shared template as the global tenant's list shows it, every field of it.
    private async Task<string> ReadShared()
    {
        using var templates = await ReadTemplates(Permission.Secrets).ConfigureAwait(false);
        return Items(templates).Single(row => IsNamed(row, _template)).GetRawText();
    }

    private async Task<JsonDocument> ReadTemplates(Permission person)
    {
        var answer = await SendAs(person, HttpMethod.Get, "/workspace-templates?skip=0&take=100", null).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
        return answer.Json();
    }

    private string Source() => $"/workspaces/{_promotion.SourceMade.Name}";

    private Task<Answer> Send(HttpMethod method, string route, string? json) =>
        _state.SendAsAsync(Permission.Promote, method, $"{Routes}{route}", json, CancellationToken.None);

    private Task<Answer> SaveTemplateAs(Permission person, string itemType) => SendAs(person, HttpMethod.Post, "/workspace-templates", JsonSerializer.Serialize(new
    {
        name = _template,
        singularName = "Scenario workspace",
        pluralName = "Scenario workspaces",
        isOffered = true,
        isDefault = false,
        holdsDevelopmentWork = false,
        acceptsPromotions = false,
        itemTypes = new[] { itemType },
        roles = new[] { new { name = "Reviewer", rank = 5, mayChangeWorkspace = false, mayManageMembers = false, rights = new[] { Right(itemType, true) } } },
    }));

    private Task<Answer> DeleteTemplateAs(Permission person) => SendAs(person, HttpMethod.Delete, $"/workspace-templates/{_template}", null);

    private Task<Answer> SendAs(Permission person, HttpMethod method, string route, string? json) =>
        _state.SendAsAsync(person, method, $"{Routes}{route}", json, CancellationToken.None);
}
