using System;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>The steps of the description search of the data view list.</summary>
[Binding]
internal sealed class DataViewSearchSteps
{
    private const string PartLengthVariable = "FDW_SCENARIO_PART_LENGTH";
    private const string BrokenViewVariable = "FDW_SCENARIO_BROKEN_VIEW";
    private const string BrokenViewChildVariable = "FDW_SCENARIO_BROKEN_VIEW_CHILD";
    private const string Route = $"{ListSearchCalls.Routes}/data-views";
    private const int BoundaryRun = 10;

    private readonly ScenarioState _state;
    private readonly DescriptionSearchState _search;
    private readonly ListSearchState _lists;

    public DataViewSearchSteps(ScenarioState state, DescriptionSearchState search, ListSearchState lists)
    {
        _state = state;
        _search = search;
        _lists = lists;
    }

    [Given("a data view {string} with no description")]
    public Task Undescribed(string alias) => Make(alias, null, null, null, null);

    [Given("a data view {string} with the description {string}")]
    public Task Described(string alias, string description) => Make(alias, null, _search.Expand(description), null, null);

    [Given("a data view {string} with the display name {string}")]
    public Task DisplayName(string alias, string displayName) => Make(alias, _search.Expand(displayName), null, null, null);

    [Given("a data view {string} of the view {string} with no description")]
    public Task Child(string alias, string parent) => Make(alias, null, null, _lists.Thing(parent).Name, null);

    // One unbroken run of letters fills the first part to the host's part length, so the second part begins at the first word of the rest.
    [Given(@"^a data view ""(.*)"" whose description fills its first part from \{head\} and then reads ""(.*)""$")]
    public Task TwoParts(string alias, string rest)
    {
        var length = int.Parse(ScenarioHost.Required(PartLengthVariable), CultureInfo.InvariantCulture);
        var head = _search.Word("head");
        var first = head + new string('a', length - head.Length);
        return Make(alias, null, first + _search.Expand(rest), null, first);
    }

    // A name made of "A" and the broken view's own name holds that name and sorts before it, since the broken view's name starts with "Z".
    [Given("a data view {string} that sorts before the broken one and is found with it")]
    public Task BeforeBroken(string alias) => Create($"A{BrokenName()}", alias, null, null, null, null);

    [Given("the data view {string} has a sample described as {string}")]
    public Task Sample(string alias, string description) =>
        DescriptionSearchCalls.AddSample(_state, _lists.Thing(alias).Name, _search.Expand(description), CancellationToken.None);

    [Given("the data view whose description the fixture broke")]
    public void Broken() => _lists.Broken = ScenarioHost.Required(BrokenViewVariable);

    [Given("the child of the broken data view, made before it was broken")]
    public void BrokenChild() => _lists.BrokenChild = ScenarioHost.Required(BrokenViewChildVariable);

    [When("the person searches the data views for {string}")]
    public Task Search(string text) => Ask(Permission.Write, ListSearchCalls.Query(_search.Expand(text), null, null, null, false));

    [When("the person searches the data views for {string} matching {string}")]
    public Task SearchMatching(string text, string match) => Ask(Permission.Write, ListSearchCalls.Query(_search.Expand(text), match, null, null, false));

    [When("the person searches the data views for the name of {string}")]
    public Task SearchName(string alias) => Ask(Permission.Write, ListSearchCalls.Query(_lists.Thing(alias).Name, null, null, null, false));

    [When("the person searches the data views for the name of the broken data view")]
    public Task SearchBroken() => Ask(Permission.Write, ListSearchCalls.Query(BrokenName(), null, null, null, false));

    [When("the person searches the data views for the name of the broken data view taking {int} with the total")]
    public Task SearchBrokenPage(int take) => Ask(Permission.Write, ListSearchCalls.Query(BrokenName(), null, 0, take, true));

    [When("the person searches the data views for the name of the child of the broken data view")]
    public Task SearchBrokenChild() => Ask(Permission.Write, ListSearchCalls.Query(ChildName(), null, null, null, false));

    [When("the person searches the data views for the first part of {string} matching {string}")]
    public Task SearchFirstPart(string alias, string match) => Ask(Permission.Write, ListSearchCalls.Query(FirstPart(alias), match, null, null, false));

    [When("the person searches the data views for the text across the first boundary of {string}")]
    public Task SearchAcross(string alias)
    {
        var first = FirstPart(alias);
        var description = _lists.Thing(alias).Description!;
        return Ask(Permission.Write, ListSearchCalls.Query(
            string.Concat(first.AsSpan(first.Length - BoundaryRun), description.AsSpan(first.Length, BoundaryRun)), null, null, null, false));
    }

    [When("the person searches the data views for {string} taking {int} with the total")]
    public Task SearchPage(string text, int take) => Ask(Permission.Write, ListSearchCalls.Query(_search.Expand(text), null, 0, take, true));

    [When("the person searches the data views for {string} skipping {int} and taking {int} with the total")]
    public Task SearchLaterPage(string text, int skip, int take) => Ask(Permission.Write, ListSearchCalls.Query(_search.Expand(text), null, skip, take, true));

    [When("a person of another tenant searches the data views for {string}")]
    public Task SearchAsOtherTenant(string text) => Ask(Permission.OtherTenant, ListSearchCalls.Query(_search.Expand(text), null, null, null, false));

    [When("the person changes the description of the data view {string} to {string}")]
    public Task Change(string alias, string description) =>
        ListSearchCalls.DescribeView(_state, _lists.Thing(alias).Name, _search.Expand(description), CancellationToken.None);

    [Then("the child of the broken data view is listed with its parent")]
    public void ChildListed()
    {
        using var json = _state.Answered.Json();
        var items = json.RootElement.GetProperty("items").EnumerateArray().ToList();
        items.Select(item => item.GetProperty("name").GetString()).ShouldBe([ChildName()], _state.Answered.Body);
        items[0].GetProperty("parentName").GetString().ShouldBe(BrokenName(), _state.Answered.Body);
        (!json.RootElement.TryGetProperty("error", out var error) || error.ValueKind == JsonValueKind.Null).ShouldBeTrue(_state.Answered.Body);
    }

    private Task Make(string alias, string? displayName, string? description, string? parentName, string? firstPart) =>
        Create($"ScenarioView{Guid.NewGuid():N}"[..28], alias, displayName, description, parentName, firstPart);

    private async Task Create(string name, string alias, string? displayName, string? description, string? parentName, string? firstPart)
    {
        var subject = parentName is null ? await Subject().ConfigureAwait(false) : null;

        // The name is kept before the call, so the hook removes a view whose creation answered something unexpected.
        _lists.Views.Add(name);
        await ListSearchCalls.CreateView(_state, name, displayName, description, subject, parentName, CancellationToken.None).ConfigureAwait(false);
        _lists.Things[alias] = new ListSearchThing(name, description, firstPart, null, null);
    }

    // The one data set the scenario's views show, made when the first view is.
    private async Task<string> Subject()
    {
        if (_lists.SubjectDataSetId is { } made)
            return made;

        var name = $"ScenarioSubject{Guid.NewGuid():N}"[..28];
        _lists.DataSets.Add(name);
        await DescriptionSearchCalls.Create(_state, name, null, null, CancellationToken.None).ConfigureAwait(false);
        return _lists.SubjectDataSetId = await ListSearchCalls.DataSetId(_state, name, CancellationToken.None).ConfigureAwait(false);
    }

    private async Task Ask(Permission person, string query) =>
        _state.Last = await ListSearchCalls.Get(_state, person, Route + query, CancellationToken.None).ConfigureAwait(false);

    private string BrokenName() =>
        _lists.Broken ?? throw new InvalidOperationException("The scenario asks for the broken data view before the step that reads which one it is.");

    private string ChildName() =>
        _lists.BrokenChild ?? throw new InvalidOperationException("The scenario asks for the child of the broken data view before the step that reads which one it is.");

    private string FirstPart(string alias) =>
        _lists.Thing(alias).FirstPart ?? throw new InvalidOperationException($"The data view '{alias}' was not given a description of two parts.");
}
