using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>The steps of the description search of the three container lists: of all data stores, of one data store and of one path.</summary>
[Binding]
internal sealed class ContainerSearchSteps
{
    private const string AllStoresRoute = $"{ListSearchCalls.Routes}/datastore-containers";

    private readonly ScenarioState _state;
    private readonly DescriptionSearchState _search;
    private readonly ListSearchState _lists;

    public ContainerSearchSteps(ScenarioState state, DescriptionSearchState search, ListSearchState lists)
    {
        _state = state;
        _search = search;
        _lists = lists;
    }

    // A name made of "A" and the other container's holds that name and sorts before it.
    [Given("a data store {string} holding a container that sorts before {string} and is found with it")]
    public async Task Before(string alias, string other)
    {
        var name = string.Create(CultureInfo.InvariantCulture, $"ScenarioList{Guid.NewGuid():N}")[..28];
        var container = $"A{other}";
        var path = ScenarioHost.Required(ScenarioHost.PathVariable);
        _lists.Stores.Add(name);
        await ListSearchCalls.CreateStore(_state, name, null, null, [ListSearchCalls.Container(container, null, null)], CancellationToken.None).ConfigureAwait(false);
        _lists.Things[alias] = new ListSearchThing(name, null, null, name, path);
        _lists.Things[$"{alias} container"] = new ListSearchThing(container, null, null, name, path);
    }

    [When("the person searches the containers of {string} for {string} in the {string} list")]
    public Task Search(string alias, string text, string list) => Ask(alias, list, ListSearchCalls.Query(_search.Expand(text), null, null, null, false));

    [When("the person searches the containers of {string} for {string} matching {string} in the {string} list")]
    public Task SearchMatching(string alias, string text, string match, string list) =>
        Ask(alias, list, ListSearchCalls.Query(_search.Expand(text), match, null, null, false));

    [When("the person searches the containers of {string} for {string} taking {int} with the total in the {string} list")]
    public Task SearchPage(string alias, string text, int take, string list) =>
        Ask(alias, list, ListSearchCalls.Query(_search.Expand(text), null, 0, take, true));

    [When("the person searches the containers of {string} for {string} skipping {int} and taking {int} with the total in the {string} list")]
    public Task SearchLaterPage(string alias, string text, int skip, int take, string list) =>
        Ask(alias, list, ListSearchCalls.Query(_search.Expand(text), null, skip, take, true));

    [When("a person of another tenant searches the containers of all data stores for {string}")]
    public async Task SearchAsOtherTenant(string text) => _state.Last = await ListSearchCalls.Get(
        _state, Permission.OtherTenant, AllStoresRoute + ListSearchCalls.Query(_search.Expand(text), null, null, null, false), CancellationToken.None).ConfigureAwait(false);

    // The list of all stores is not narrowed to the thing's store: the words searched for are held by nothing else.
    private async Task Ask(string alias, string list, string query)
    {
        var thing = _lists.Thing(alias);
        var store = thing.StoreName ?? throw new InvalidOperationException($"'{alias}' is not a data store or a container.");
        var route = list switch
        {
            "all stores" => AllStoresRoute,
            "one store" => $"{ListSearchCalls.Routes}/datastores/{store}/containers",
            "one path" => $"{ListSearchCalls.Routes}/datastores/{store}/paths/{await PathId(thing, store).ConfigureAwait(false)}/containers",
            _ => throw new ArgumentOutOfRangeException(nameof(list), list, "The scenario asks for a container list this run does not know."),
        };

        _state.Last = await _state.SendAsync(System.Net.Http.HttpMethod.Get, route + query, null, CancellationToken.None).ConfigureAwait(false);
    }

    private Task<string> PathId(ListSearchThing thing, string store) => ListSearchCalls.PathId(
        _state, store, thing.PathName ?? throw new InvalidOperationException($"'{thing.Name}' states no path."), CancellationToken.None);
}
