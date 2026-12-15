using System;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>The steps of the description search of the connection, evaluation, transformation and workspace lists.</summary>
[Binding]
internal sealed class ConfigurationListSteps
{
    private const string PartLengthVariable = "FDW_SCENARIO_PART_LENGTH";
    private const string Kinds = "(connection|evaluation|transformation|workspace)";
    private const int BoundaryRun = 10;

    private readonly ScenarioState _state;
    private readonly DescriptionSearchState _words;
    private readonly ConfigurationListState _lists;

    public ConfigurationListSteps(ScenarioState state, DescriptionSearchState words, ConfigurationListState lists)
    {
        _state = state;
        _words = words;
        _lists = lists;
    }

    [Given("a person who may read and change the configuration lists")]
    public void PersonWhoConfigures() => _state.Person = Permission.Configure;

    [Given(@"^the " + Kinds + @" ""([^""]*)"" with no description$")]
    public Task Undescribed(string kind, string alias) => Make(kind, alias, null, null);

    [Given(@"^the " + Kinds + @" ""([^""]*)"" described as ""([^""]*)""$")]
    public Task Described(string kind, string alias, string description) => Make(kind, alias, _words.Expand(description), null);

    // One unbroken run of letters fills the first part to the host's part length, so the second part begins at the first word of the rest.
    [Given(@"^the " + Kinds + @" ""([^""]*)"" whose description fills its first part from \{head\} and then reads ""([^""]*)""$")]
    public Task TwoParts(string kind, string alias, string rest)
    {
        var length = int.Parse(ScenarioHost.Required(PartLengthVariable), CultureInfo.InvariantCulture);
        var head = _words.Word("head");
        var first = head + new string('a', length - head.Length);
        return Make(kind, alias, first + _words.Expand(rest), first);
    }

    // The fixture breaks one thing of each kind; the run names it in FDW_SCENARIO_BROKEN_<KIND>.
    [Given(@"^the " + Kinds + @" whose description the fixture broke$")]
    public void Broken(string kind)
        => _lists.Broken = new ConfigurationListState.Made(kind, ScenarioHost.Required($"FDW_SCENARIO_BROKEN_{kind.ToUpperInvariant()}"), null, null);

    [When(@"^(?:the person|a person of another tenant) searches the " + Kinds + @" list for the name of ""([^""]*)""$")]
    public Task SearchName(string kind, string alias) => Ask(Permission.Configure, kind, _lists.Thing(alias).Name, null);

    [When(@"^the person searches the " + Kinds + @" list for ""([^""]*)""$")]
    public Task Search(string kind, string text) => Ask(Permission.Configure, kind, _words.Expand(text), null);

    [When(@"^a person of another tenant searches the " + Kinds + @" list for ""([^""]*)""$")]
    public Task SearchAsOtherTenant(string kind, string text) => Ask(Permission.OtherTenant, kind, _words.Expand(text), null);

    [When(@"^the person searches the " + Kinds + @" list for ""([^""]*)"" matching ""([^""]*)""$")]
    public Task SearchMatching(string kind, string text, string match) => Ask(Permission.Configure, kind, _words.Expand(text), match);

    [When(@"^the person searches the " + Kinds + @" list for the first part of ""([^""]*)"" matching ""([^""]*)""$")]
    public Task SearchFirstPart(string kind, string alias, string match) => Ask(Permission.Configure, kind, FirstPart(alias), match);

    [When(@"^the person searches the " + Kinds + @" list for the text across the first boundary of ""([^""]*)""$")]
    public Task SearchAcross(string kind, string alias)
    {
        var first = FirstPart(alias);
        var description = _lists.Thing(alias).Description
            ?? throw new InvalidOperationException($"'{alias}' was not given a description.");
        return Ask(Permission.Configure, kind, string.Concat(first.AsSpan(first.Length - BoundaryRun), description.AsSpan(first.Length, BoundaryRun)), null);
    }

    [When(@"^the person searches the " + Kinds + @" list for ""([^""]*)"" taking (\d+) with the total$")]
    public Task SearchPage(string kind, string text, int take) => AskPage(Permission.Configure, kind, _words.Expand(text), 0, take);

    [When(@"^the person searches the " + Kinds + @" list for ""([^""]*)"" skipping (\d+) and taking (\d+) with the total$")]
    public Task SearchLaterPage(string kind, string text, int skip, int take) => AskPage(Permission.Configure, kind, _words.Expand(text), skip, take);

    [When(@"^a person who holds no permission searches the " + Kinds + @" list for ""([^""]*)"" taking (\d+) with the total$")]
    public Task SearchPageAsNobody(string kind, string text, int take) => AskPage(Permission.None, kind, _words.Expand(text), 0, take);

    [When(@"^the person searches the " + Kinds + @" list for the name of the broken one$")]
    public Task SearchBroken(string kind) => Ask(Permission.Configure, kind, BrokenThing().Name, null);

    [When("the person reads the broken connection")]
    public async Task ReadBroken() => _state.Last = await ConfigurationListCalls.Read(
        _state, BrokenThing().Kind, BrokenThing().Name, CancellationToken.None).ConfigureAwait(false);

    [When("the person changes the description of the listed {string} to {string}")]
    public Task Change(string alias, string description)
        => ConfigurationListCalls.Describe(_state, _lists, _lists.Thing(alias).Kind, _lists.Thing(alias).Name, _words.Expand(description), CancellationToken.None);

    [Then("the list answers exactly {string}")]
    public void AnswersExactly(string alias)
    {
        using var json = Listed();
        json.RootElement.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("name").GetString())
            .ShouldBe([_lists.Thing(alias).Name], _state.Answered.Body);
    }

    [Then("the list answers nothing")]
    public void AnswersNothing()
    {
        using var json = Listed();
        json.RootElement.GetProperty("items").GetArrayLength().ShouldBe(0, _state.Answered.Body);
    }

    [Then("the configuration list shows {string} with no description")]
    public void ShowsNone(string alias)
    {
        using var json = Listed();
        var shown = Item(json, alias);
        (!shown.TryGetProperty("description", out var description) || description.ValueKind == JsonValueKind.Null
            || string.IsNullOrEmpty(description.GetString())).ShouldBeTrue(_state.Answered.Body);
    }

    [Then("the configuration list shows {string} with the description {string}")]
    public void Shows(string alias, string description)
    {
        using var json = Listed();
        Item(json, alias).GetProperty("description").GetString().ShouldBe(_words.Expand(description), _state.Answered.Body);
    }

    [Then("the list answers {int} of a total of {int} and says more follow")]
    public void PageWithMore(int held, int total) => Page(held, total, true);

    [Then("the list answers {int} of a total of {int} and says no more follow")]
    public void LastPage(int held, int total) => Page(held, total, false);

    private void Page(int held, int total, bool more)
    {
        using var json = Listed();
        json.RootElement.GetProperty("items").GetArrayLength().ShouldBe(held, _state.Answered.Body);
        json.RootElement.GetProperty("total").GetInt32().ShouldBe(total, _state.Answered.Body);
        json.RootElement.GetProperty("hasMore").GetBoolean().ShouldBe(more, _state.Answered.Body);
    }

    private async Task Make(string kind, string alias, string? description, string? firstPart)
    {
        var name = $"ScenarioList{Guid.NewGuid():N}"[..28];

        // Kept before the call: a thing that was made is removed even when its answer is not the one expected.
        _lists.Things[alias] = new ConfigurationListState.Made(kind, name, description, firstPart);
        await ConfigurationListCalls.Create(_state, _lists, kind, name, description, CancellationToken.None).ConfigureAwait(false);
    }

    private async Task Ask(Permission person, string kind, string text, string? match) => _state.Last = await ConfigurationListCalls.Search(
        _state, person, kind, text, match, null, null, false, CancellationToken.None).ConfigureAwait(false);

    private async Task AskPage(Permission person, string kind, string text, int skip, int take) => _state.Last = await ConfigurationListCalls.Search(
        _state, person, kind, text, null, skip, take, true, CancellationToken.None).ConfigureAwait(false);

    private ConfigurationListState.Made BrokenThing() =>
        _lists.Broken ?? throw new InvalidOperationException("The scenario asks about the broken one before the step that reads which one it is.");

    private string FirstPart(string alias) =>
        _lists.Thing(alias).FirstPart ?? throw new InvalidOperationException($"'{alias}' was not given a description of two parts.");

    private JsonDocument Listed()
    {
        _state.Answered.Status.ShouldBe(200, _state.Answered.Body);
        return _state.Answered.Json();
    }

    private JsonElement Item(JsonDocument json, string alias) => json.RootElement.GetProperty("items").EnumerateArray()
        .Single(item => string.Equals(item.GetProperty("name").GetString(), _lists.Thing(alias).Name, StringComparison.Ordinal));
}
