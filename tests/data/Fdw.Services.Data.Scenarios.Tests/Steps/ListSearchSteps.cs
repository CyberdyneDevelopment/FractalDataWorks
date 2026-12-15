using System;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>The steps the description search scenarios of the data store, container and data view lists share: who asks and what an answer lists.</summary>
[Binding]
internal sealed class ListSearchSteps
{
    private const string BrokenContainerVariable = "FDW_SCENARIO_BROKEN_CONTAINER";
    private static readonly string[] FixtureContainers = ["SearchOwn", "SearchParts", "SearchBare"];

    private readonly ScenarioState _state;
    private readonly DescriptionSearchState _search;
    private readonly ListSearchState _lists;

    public ListSearchSteps(ScenarioState state, DescriptionSearchState search, ListSearchState lists)
    {
        _state = state;
        _search = search;
        _lists = lists;
    }

    [Given("a person who may read and change data stores")]
    [Given("a person who may read and change data views")]
    public void PersonChanging() => _state.Person = Permission.Write;

    [Given("a person who may read the containers of all data stores and not the data stores")]
    public void PersonReadingContainersOnly() => _state.Person = Permission.Containers;

    // The containers are declared by Fixture/setup-search-containers.sql, which a database reset removes (scen-desc-170): the step looks for all three first,
    // so a run without the fixture fails here naming the script, not later as a search that finds nothing. It asks as the person who may not read data stores,
    // whose list of all containers reads no description, so it answers inside the @broken-container window too.
    [Given("the fixture containers are declared in the data store {string}")]
    public async Task Fixture(string alias)
    {
        var store = ScenarioHost.Required(ScenarioHost.DataStoreVariable);
        var path = ScenarioHost.Required(ScenarioHost.PathVariable);
        foreach (var container in FixtureContainers)
        {
            var found = await ListSearchCalls.Get(
                _state, Permission.Containers, $"{ListSearchCalls.Routes}/datastore-containers?q={container}", CancellationToken.None).ConfigureAwait(false);
            found.Status.ShouldBe(200, found.Body);
            using var json = found.Json();
            Items(json).Select(Name).ShouldContain(
                container,
                $"The fixture container {container} is not declared in the data store {store}: run Fixture/setup-search-containers.sql and restart the host. {found.Body}");
        }

        _lists.Things[alias] = new ListSearchThing(store, null, null, store, path);
        _lists.Things["SearchOwn"] = new ListSearchThing("SearchOwn", "The qfixtureown ledger", null, store, path);
        _lists.Things["SearchParts"] = new ListSearchThing("SearchParts", "qfixturehead filler qfixtureone qfixturetwo qfixturetail", null, store, path);
        _lists.Things["SearchBare"] = new ListSearchThing("SearchBare", null, null, store, path);
    }

    // The @broken-container scenarios read a description the fixture broke, so they run only between Fixture/setup-description-broken.sql and its teardown.
    // The run states that window with FDW_SCENARIO_BROKEN_CONTAINER; without it the scenario fails naming the variable instead of answering wrongly.
    [Given("the fixture broke the description of the container {string}")]
    public static void BrokenContainer(string container) =>
        ScenarioHost.Required(BrokenContainerVariable).ShouldBe(container, $"{BrokenContainerVariable} states the container setup-description-broken.sql broke");

    [Then("the answer lists exactly {string}")]
    public void ListsExactly(string alias)
    {
        using var json = Found();
        Items(json).Select(Name).ShouldBe([_lists.Thing(alias).Name], _state.Answered.Body);
    }

    [Then("the row {string} shows no description")]
    public void ShowsNone(string alias)
    {
        using var json = Found();
        var shown = Item(json, alias);
        (!shown.TryGetProperty("description", out var description) || description.ValueKind == JsonValueKind.Null).ShouldBeTrue(_state.Answered.Body);
    }

    [Then("the row {string} shows the description {string}")]
    public void Shows(string alias, string description)
    {
        using var json = Found();
        Item(json, alias).GetProperty("description").GetString().ShouldBe(_search.Expand(description), _state.Answered.Body);
    }

    [Then("the row {string} shows its whole description")]
    public void ShowsWhole(string alias)
    {
        using var json = Found();
        Item(json, alias).GetProperty("description").GetString().ShouldBe(_lists.Thing(alias).Description, _state.Answered.Body);
    }

    [Then("the row {string} shows the parent {string}")]
    public void ShowsParent(string alias, string parent)
    {
        using var json = Found();
        Item(json, alias).GetProperty("parentName").GetString().ShouldBe(_lists.Thing(parent).Name, _state.Answered.Body);
    }

    [Then("the answer holds {int} of a total of {int} and says more follow")]
    public void PageWithMore(int held, int total) => Page(held, total, true);

    [Then("the answer holds {int} of a total of {int} and says no more follow")]
    public void LastPage(int held, int total) => Page(held, total, false);

    [Then("the answer says descriptions were left out")]
    public void DescriptionsLeftOut()
    {
        using var json = Found();
        json.RootElement.TryGetProperty("leftOut", out var leftOut).ShouldBeTrue(_state.Answered.Body);
        leftOut.EnumerateArray().Select(member => member.GetString()).ShouldBe(["description"], _state.Answered.Body);
    }

    [Then("the answer says nothing was left out")]
    public void NothingLeftOut()
    {
        using var json = Found();
        json.RootElement.TryGetProperty("leftOut", out _).ShouldBeFalse(_state.Answered.Body);
    }

    private void Page(int held, int total, bool more)
    {
        using var json = Found();
        json.RootElement.GetProperty("items").GetArrayLength().ShouldBe(held, _state.Answered.Body);
        json.RootElement.GetProperty("total").GetInt32().ShouldBe(total, _state.Answered.Body);
        json.RootElement.GetProperty("hasMore").GetBoolean().ShouldBe(more, _state.Answered.Body);
    }

    private JsonDocument Found()
    {
        _state.Answered.Status.ShouldBe(200, _state.Answered.Body);
        var json = _state.Answered.Json();
        // A page that failed part way answers 200 with the failure after its items.
        (!json.RootElement.TryGetProperty("error", out var error) || error.ValueKind == JsonValueKind.Null).ShouldBeTrue(_state.Answered.Body);
        return json;
    }

    private static JsonElement.ArrayEnumerator Items(JsonDocument json) => json.RootElement.GetProperty("items").EnumerateArray();

    // The list of all stores' containers shows a container's name as containerName; every other list shows name.
    private static string? Name(JsonElement item) =>
        item.TryGetProperty("containerName", out var container) ? container.GetString() : item.GetProperty("name").GetString();

    private JsonElement Item(JsonDocument json, string alias) =>
        Items(json).Single(item => string.Equals(Name(item), _lists.Thing(alias).Name, StringComparison.Ordinal));
}
