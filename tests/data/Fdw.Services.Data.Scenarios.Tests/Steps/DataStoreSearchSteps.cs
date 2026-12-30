using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>The steps of the description search of the data store list.</summary>
[Binding]
internal sealed class DataStoreSearchSteps
{
    private const string PartLengthVariable = "FDW_SCENARIO_PART_LENGTH";
    private const string BrokenStoreVariable = "FDW_SCENARIO_BROKEN_DATASTORE";
    private const string Route = $"{ListSearchCalls.Routes}/datastores";
    private const int BoundaryRun = 10;
    private const int EveryPageTake = 100;

    private readonly ScenarioState _state;
    private readonly DescriptionSearchState _search;
    private readonly ListSearchState _lists;
    private readonly List<string> _paged = [];
    private int? _pagedTotal;

    public DataStoreSearchSteps(ScenarioState state, DescriptionSearchState search, ListSearchState lists)
    {
        _state = state;
        _search = search;
        _lists = lists;
    }

    [Given("a data store {string} with no description")]
    public Task Undescribed(string alias) => Make(alias, null, null, null, null, null);

    [Given("a data store {string} with the description {string}")]
    public Task Described(string alias, string description) => Make(alias, _search.Expand(description), null, null, null, null);

    [Given("a data store {string} whose path is described as {string}")]
    public Task PathDescribed(string alias, string description) => Make(alias, null, _search.Expand(description), null, null, null);

    [Given("a data store {string} whose field is described as {string}")]
    public Task FieldDescribed(string alias, string description) => Make(alias, null, null, _search.Expand(description), null, null);

    [Given("a data store {string} whose key is described as {string}")]
    public Task KeyDescribed(string alias, string description) => Make(alias, null, null, null, _search.Expand(description), null);

    [Given("a data store {string} whose field and key are described as {string}")]
    public Task FieldAndKeyDescribed(string alias, string description) =>
        Make(alias, null, null, _search.Expand(description), _search.Expand(description), null);

    // One unbroken run of letters fills the first part to the host's part length, so the second part begins at the first word of the rest.
    [Given(@"^a data store ""(.*)"" whose description fills its first part from \{head\} and then reads ""(.*)""$")]
    public Task TwoParts(string alias, string rest)
    {
        var length = int.Parse(ScenarioHost.Required(PartLengthVariable), CultureInfo.InvariantCulture);
        var head = _search.Word("head");
        var first = head + new string('a', length - head.Length);
        return Make(alias, first + _search.Expand(rest), null, null, null, first);
    }

    [Given("a data store {string} whose {int} containers each hold a field described as {string}")]
    public async Task Containers(string alias, int count, string description)
    {
        var name = NewName();
        var containers = Enumerable.Range(1, count)
            .Select(number => ListSearchCalls.Container(string.Create(CultureInfo.InvariantCulture, $"{name}C{number}"), _search.Expand(description), null))
            .ToList();
        _lists.Stores.Add(name);
        await ListSearchCalls.CreateStore(_state, name, null, null, containers, CancellationToken.None).ConfigureAwait(false);
        _lists.Things[alias] = new ListSearchThing(name, null, null, name, ScenarioHost.Required(ScenarioHost.PathVariable));
    }

    // A name made of "A" and the broken store's own name holds that name and sorts before it, since the broken store's name starts with "Z".
    [Given("a data store {string} that sorts before the broken one and is found with it")]
    public Task BeforeBroken(string alias) => Create($"A{BrokenName()}", alias, null, null, null, null, null);

    [Given("the data stores {string} and {string} carry one tag")]
    public async Task Tagged(string first, string second)
    {
        var tag = NewName();
        _lists.Tag = tag;
        await ListSearchCalls.Tag(_state, tag, [_lists.Thing(first).Name, _lists.Thing(second).Name], CancellationToken.None).ConfigureAwait(false);
    }

    [Given("the data store whose description the fixture broke")]
    public void Broken() => _lists.Broken = ScenarioHost.Required(BrokenStoreVariable);

    [When("the person searches the data stores for {string}")]
    public Task Search(string text) => Ask(Permission.Write, ListSearchCalls.Query(_search.Expand(text), null, null, null, false));

    [When("the person searches the data stores for {string} matching {string}")]
    public Task SearchMatching(string text, string match) => Ask(Permission.Write, ListSearchCalls.Query(_search.Expand(text), match, null, null, false));

    [When("the person searches the data stores for the name of {string}")]
    public Task SearchName(string alias) => Ask(Permission.Write, ListSearchCalls.Query(_lists.Thing(alias).Name, null, null, null, false));

    [When("the person searches the data stores for the name of the broken data store")]
    public Task SearchBroken() => Ask(Permission.Write, ListSearchCalls.Query(BrokenName(), null, null, null, false));

    [When("the person searches the data stores for the name of the broken data store taking {int} with the total")]
    public Task SearchBrokenPage(int take) => Ask(Permission.Write, ListSearchCalls.Query(BrokenName(), null, 0, take, true));

    [When("the person searches the data stores for the first part of {string} matching {string}")]
    public Task SearchFirstPart(string alias, string match) => Ask(Permission.Write, ListSearchCalls.Query(FirstPart(alias), match, null, null, false));

    [When("the person searches the data stores for the text across the first boundary of {string}")]
    public Task SearchAcross(string alias)
    {
        var first = FirstPart(alias);
        var description = _lists.Thing(alias).Description!;
        return Ask(Permission.Write, ListSearchCalls.Query(
            string.Concat(first.AsSpan(first.Length - BoundaryRun), description.AsSpan(first.Length, BoundaryRun)), null, null, null, false));
    }

    [When("the person searches the data stores for {string} taking {int} with the total")]
    public Task SearchPage(string text, int take) => Ask(Permission.Write, ListSearchCalls.Query(_search.Expand(text), null, 0, take, true));

    [When("the person searches the data stores for {string} skipping {int} and taking {int} with the total")]
    public Task SearchLaterPage(string text, int skip, int take) => Ask(Permission.Write, ListSearchCalls.Query(_search.Expand(text), null, skip, take, true));

    [When("the person searches the data stores for {string} with that tag, taking {int} with the total")]
    public Task SearchTagged(string text, int take) => Ask(Permission.Write, ListSearchCalls.Query(_search.Expand(text), null, 0, take, true)
        + $"&tag={Uri.EscapeDataString(_lists.Tag ?? throw new InvalidOperationException("The scenario narrows to a tag before it made one."))}");

    [When("the person searches the data stores for {string} keeping only {string}")]
    public async Task SearchOnly(string text, string alias)
    {
        var id = await ListSearchCalls.StoreId(_state, _lists.Thing(alias).Name, CancellationToken.None).ConfigureAwait(false);
        await Ask(Permission.Write, $"{ListSearchCalls.Query(_search.Expand(text), null, null, null, false)}&id={id}").ConfigureAwait(false);
    }

    [When("a person of another tenant searches the data stores for {string}")]
    public Task SearchAsOtherTenant(string text) => Ask(Permission.OtherTenant, ListSearchCalls.Query(_search.Expand(text), null, null, null, false));

    [When("the person changes the description of the data store {string} to {string}")]
    public Task Change(string alias, string description) =>
        ListSearchCalls.DescribeStore(_state, _lists.Thing(alias).Name, _search.Expand(description), CancellationToken.None);

    [When("the person pages through every data store with the total")]
    public async Task EveryPage()
    {
        var skip = 0;
        bool more;
        do
        {
            await Ask(Permission.Write, string.Create(CultureInfo.InvariantCulture, $"?skip={skip}&take={EveryPageTake}&total=true")).ConfigureAwait(false);
            _state.Answered.Status.ShouldBe(200, _state.Answered.Body);
            using var json = _state.Answered.Json();
            _pagedTotal ??= json.RootElement.GetProperty("total").GetInt32();
            _paged.AddRange(json.RootElement.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("name").GetString()!));
            more = json.RootElement.GetProperty("hasMore").GetBoolean();
            skip += EveryPageTake;
        }
        while (more);
    }

    [Then("the total is the number of data stores the pages list")]
    public void TotalIsListed() => _pagedTotal.ShouldBe(_paged.Count);

    [Then("no page lists the data store {string}")]
    public void NeverListed(string name) => _paged.ShouldNotContain(name);

    private Task Make(string alias, string? description, string? pathDescription, string? fieldDescription, string? keyDescription, string? firstPart) =>
        Create(NewName(), alias, description, pathDescription, fieldDescription, keyDescription, firstPart);

    private async Task Create(
        string name, string alias, string? description, string? pathDescription, string? fieldDescription, string? keyDescription, string? firstPart)
    {
        var container = $"{name}C";
        var path = ScenarioHost.Required(ScenarioHost.PathVariable);

        // The name is kept before the call, so the hook removes a store whose creation answered something unexpected.
        _lists.Stores.Add(name);
        await ListSearchCalls.CreateStore(
            _state, name, description, pathDescription, [ListSearchCalls.Container(container, fieldDescription, keyDescription)], CancellationToken.None)
            .ConfigureAwait(false);
        _lists.Things[alias] = new ListSearchThing(name, description, firstPart, name, path);
        _lists.Things[$"{alias} container"] = new ListSearchThing(container, null, null, name, path);
    }

    private static string NewName() => $"ScenarioList{Guid.NewGuid():N}"[..28];

    private string BrokenName() =>
        _lists.Broken ?? throw new InvalidOperationException("The scenario asks for the broken data store before the step that reads which one it is.");

    private async Task Ask(Permission person, string query) =>
        _state.Last = await ListSearchCalls.Get(_state, person, Route + query, CancellationToken.None).ConfigureAwait(false);

    private string FirstPart(string alias) =>
        _lists.Thing(alias).FirstPart ?? throw new InvalidOperationException($"The data store '{alias}' was not given a description of two parts.");
}
