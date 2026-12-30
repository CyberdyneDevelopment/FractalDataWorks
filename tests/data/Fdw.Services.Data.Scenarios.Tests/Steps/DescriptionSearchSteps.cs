using System;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>The steps of the description search of the data set list.</summary>
[Binding]
internal sealed class DescriptionSearchSteps
{
    private const string TwoPartsVariable = "FDW_SCENARIO_TWO_PARTS_DATASETS";
    private const string TwoPartsFirstVariable = "FDW_SCENARIO_TWO_PARTS_FIRST_DATASETS";
    private const string TwoPartsSecondVariable = "FDW_SCENARIO_TWO_PARTS_SECOND_DATASETS";
    private const string BrokenDataSetVariable = "FDW_SCENARIO_BROKEN_DATASET";
    private const int BoundaryRun = 10;

    private readonly ScenarioState _state;
    private readonly DescriptionSearchState _search;

    public DescriptionSearchSteps(ScenarioState state, DescriptionSearchState search)
    {
        _state = state;
        _search = search;
    }

    [Given("the search reach is {string}")]
    public async Task ReachIs(string reach)
    {
        if (!_search.ReachSet)
        {
            _search.ReachBefore = await DescriptionSearchCalls.Reach(_state, CancellationToken.None).ConfigureAwait(false);
            DescriptionSearchCalls.RequireDeclaredReachIfNoRecord(_search.ReachBefore);
            _search.ReachSet = true;
        }

        await DescriptionSearchCalls.SetReach(_state, reach, CancellationToken.None).ConfigureAwait(false);
    }

    [Given("a data set {string} with no description")]
    public Task Undescribed(string alias) => Make(alias, null, null);

    [Given("a data set {string} with the description {string}")]
    public Task Described(string alias, string description) => Make(alias, _search.Expand(description), null);

    [Given("a data set {string} whose field is described as {string}")]
    public Task FieldDescribed(string alias, string description) => Make(alias, null, _search.Expand(description));

    [Given("{string} has a sample described as {string}")]
    public Task SampleDescribed(string alias, string description) =>
        DescriptionSearchCalls.AddSample(_state, _search.DataSet(alias).Name, _search.Expand(description), CancellationToken.None);

    // One unbroken run of letters fills the first part to the host's part length, so the second part begins at the first word of the rest. The route takes
    // a description of any length unless the host states a limit (FDW-8303).
    [Given(@"^a data set ""(.*)"" whose description fills its first part from \{head\} and then reads ""(.*)""$")]
    public Task TwoParts(string alias, string rest)
    {
        var head = _search.Word("head");
        var length = int.Parse(ScenarioHost.Required("FDW_SCENARIO_PART_LENGTH"), CultureInfo.InvariantCulture);
        return Make(alias, head + new string('a', length - head.Length) + _search.Expand(rest), null);
    }

    // Fixture/setup-list-two-parts.sql (DescriptionType=DataSet) splits the description of a data set the run made, and the run states its name and
    // both parts. The scenario only reads it: the hook leaves it on the host.
    [Given("the data set {string} whose description the fixture stored in two parts")]
    public void FixtureTwoParts(string alias)
    {
        var first = ScenarioHost.Required(TwoPartsFirstVariable);
        _search.DataSets[alias] = new DescriptionSearchState.Made(ScenarioHost.Required(TwoPartsVariable), first + ScenarioHost.Required(TwoPartsSecondVariable), first, true);
    }

    [Given("the data set whose description the fixture broke")]
    public void Broken() => _search.BrokenName = ScenarioHost.Required(BrokenDataSetVariable);

    [When("the person searches the data sets for {string}")]
    public Task Search(string text) => Ask(_search.Expand(text), null);

    [When("the person searches the data sets for {string} matching {string}")]
    public Task SearchMatching(string text, string match) => Ask(_search.Expand(text), match);

    [When("the person searches the data sets for the name of {string}")]
    public Task SearchName(string alias) => Ask(_search.DataSet(alias).Name, null);

    [When("the person searches the data sets for the name of the broken data set")]
    public Task SearchBroken() => Ask(_search.BrokenName ?? throw new InvalidOperationException("The scenario searches for the broken data set before the step that reads which one it is."), null);

    [When("the person searches the data sets for the second part of {string} matching {string}")]
    public Task SearchSecondPart(string alias, string match) => Ask(_search.DataSet(alias).Description![FirstPart(alias).Length..], match);

    [When("the person searches the data sets for the first part of {string} matching {string}")]
    public Task SearchFirstPart(string alias, string match) => Ask(FirstPart(alias), match);

    [When("the person searches the data sets for the text across the first boundary of {string}")]
    public Task SearchAcross(string alias)
    {
        var first = FirstPart(alias);
        var description = _search.DataSet(alias).Description!;
        return Ask(string.Concat(first.AsSpan(first.Length - BoundaryRun), description.AsSpan(first.Length, BoundaryRun)), null);
    }

    [When("the person searches the data sets for {string} taking {int} with the total")]
    public Task SearchPage(string text, int take) => AskPage(_search.Expand(text), 0, take);

    [When("the person searches the data sets for {string} skipping {int} and taking {int} with the total")]
    public Task SearchLaterPage(string text, int skip, int take) => AskPage(_search.Expand(text), skip, take);

    [When("a person of another tenant searches the data sets for {string}")]
    public async Task SearchAsOtherTenant(string text) => _state.Last = await DescriptionSearchCalls.Search(
        _state, Permission.OtherTenant, _search.Expand(text), null, null, null, false, CancellationToken.None).ConfigureAwait(false);

    [When("the person changes the description of {string} to {string}")]
    public Task Change(string alias, string description) =>
        DescriptionSearchCalls.Describe(_state, _search.DataSet(alias).Name, _search.Expand(description), CancellationToken.None);

    [Then("the search finds exactly {string}")]
    public void FindsExactly(string alias)
    {
        using var json = Found();
        json.RootElement.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("name").GetString())
            .ShouldBe([_search.DataSet(alias).Name], _state.Answered.Body);
    }

    [Then("the search finds nothing")]
    public void FindsNothing()
    {
        using var json = Found();
        json.RootElement.GetProperty("items").GetArrayLength().ShouldBe(0, _state.Answered.Body);
    }

    [Then("the found data set {string} shows no description")]
    public void ShowsNone(string alias)
    {
        using var json = Found();
        var shown = Item(json, alias);
        // A data set with no description answers an empty text.
        (!shown.TryGetProperty("description", out var description) || description.ValueKind == JsonValueKind.Null || description.GetString() is { Length: 0 })
            .ShouldBeTrue(_state.Answered.Body);
    }

    [Then("the found data set {string} shows the description {string}")]
    public void Shows(string alias, string description)
    {
        using var json = Found();
        Item(json, alias).GetProperty("description").GetString().ShouldBe(_search.Expand(description), _state.Answered.Body);
    }

    [Then("the found data set {string} shows its whole description")]
    public void ShowsWhole(string alias)
    {
        using var json = Found();
        Item(json, alias).GetProperty("description").GetString().ShouldBe(_search.DataSet(alias).Description);
    }

    [Then("the answer holds {int} data sets of a total of {int} and says more follow")]
    public void PageWithMore(int held, int total) => Page(held, total, true);

    [Then("the answer holds {int} data sets of a total of {int} and says no more follow")]
    public void LastPage(int held, int total) => Page(held, total, false);

    private void Page(int held, int total, bool more)
    {
        using var json = Found();
        json.RootElement.GetProperty("items").GetArrayLength().ShouldBe(held, _state.Answered.Body);
        json.RootElement.GetProperty("total").GetInt32().ShouldBe(total, _state.Answered.Body);
        json.RootElement.GetProperty("hasMore").GetBoolean().ShouldBe(more, _state.Answered.Body);
    }

    private async Task Make(string alias, string? description, string? fieldDescription)
    {
        var name = $"ScenarioSearch{Guid.NewGuid():N}"[..28];
        await DescriptionSearchCalls.Create(_state, name, description, fieldDescription, CancellationToken.None).ConfigureAwait(false);
        _search.DataSets[alias] = new DescriptionSearchState.Made(name, description, null, false);
    }

    private async Task Ask(string text, string? match) => _state.Last = await DescriptionSearchCalls.Search(
        _state, Permission.Write, text, match, null, null, false, CancellationToken.None).ConfigureAwait(false);

    private async Task AskPage(string text, int skip, int take) => _state.Last = await DescriptionSearchCalls.Search(
        _state, Permission.Write, text, null, skip, take, true, CancellationToken.None).ConfigureAwait(false);

    private string FirstPart(string alias) =>
        _search.DataSet(alias).FirstPart ?? throw new InvalidOperationException($"The data set '{alias}' was not given a description of two parts.");

    private JsonDocument Found()
    {
        _state.Answered.Status.ShouldBe(200, _state.Answered.Body);
        return _state.Answered.Json();
    }

    private JsonElement Item(JsonDocument json, string alias) => json.RootElement.GetProperty("items").EnumerateArray()
        .Single(item => string.Equals(item.GetProperty("name").GetString(), _search.DataSet(alias).Name, StringComparison.Ordinal));
}
