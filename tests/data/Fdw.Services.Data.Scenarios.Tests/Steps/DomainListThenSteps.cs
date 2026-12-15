using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>The steps that check what a domain list answered.</summary>
[Binding]
internal sealed class DomainListThenSteps
{
    private const string PermissionWordVariable = "FDW_SCENARIO_PERMISSION_WORD";

    private readonly ScenarioState _state;
    private readonly DomainListState _lists;
    private readonly DescriptionSearchState _words;

    public DomainListThenSteps(ScenarioState state, DomainListState lists, DescriptionSearchState words)
    {
        _state = state;
        _lists = lists;
        _words = words;
    }

    [Then("the domain list answers exactly {string}")]
    public void AnswersExactly(string alias)
    {
        using var json = Page();
        Listed(json).Select(Searched.KeyOf).ShouldBe([_lists.Thing(alias).Name], _state.Answered.Body);
    }

    [Then("the domain list answers nothing")]
    public void AnswersNothing()
    {
        using var json = Page();
        Listed(json).Count().ShouldBe(0, _state.Answered.Body);
    }

    [Then("the domain list holds the fixture permission")]
    [Then("the domain list holds the two-part thing")]
    [Then("the domain list holds the broken thing")]
    [Then("the domain list holds the fixture thing")]
    public void HoldsFixture()
    {
        using var json = Page();
        Holds(json).ShouldBeTrue(_state.Answered.Body);
    }

    [Then("the domain list does not hold the fixture permission")]
    [Then("the domain list does not hold the two-part thing")]
    [Then("the domain list does not hold the fixture thing")]
    public void DoesNotHoldFixture()
    {
        using var json = Page();
        Holds(json).ShouldBeFalse(_state.Answered.Body);
    }

    [Then("the fixture permission shows a description holding that word")]
    public void PermissionShowsWord()
    {
        using var json = Page();
        var shown = Listed(json).First(IsFixture);
        shown.GetProperty("description").GetString()!.ShouldContain(ScenarioHost.Required(PermissionWordVariable), Case.Insensitive, _state.Answered.Body);
    }

    [Then("the fixture thing shows a description holding that word")]
    public void FixtureShowsWord()
    {
        using var json = Page();
        Listed(json).First(IsFixture).GetProperty("description").GetString()!.ShouldContain(_lists.Word, Case.Insensitive, _state.Answered.Body);
    }

    [Then("the fixture thing is answered as found")]
    public void FixtureFound()
    {
        using var json = Page();
        Listed(json).First(IsFixture).GetProperty("found").GetBoolean().ShouldBeTrue(_state.Answered.Body);
    }

    [Then("the category above the fixture thing is answered, and not as found")]
    public void ParentNotFound()
    {
        using var json = Page();
        var parent = ScenarioHost.Required("FDW_SCENARIO_EVERY_ROW_CATEGORIES_PARENT_KEY");
        Listed(json).Single(item => string.Equals(Searched.KeyOf(item), parent, StringComparison.Ordinal))
            .GetProperty("found").GetBoolean().ShouldBeFalse(_state.Answered.Body);
    }

    [Then("the fixture thing shows no description")]
    public void FixtureShowsNone()
    {
        using var json = Page();
        var shown = Listed(json).First(IsFixture);
        (!shown.TryGetProperty("description", out var description) || description.ValueKind == JsonValueKind.Null).ShouldBeTrue(_state.Answered.Body);
    }

    [Then("the listed {string} shows no description")]
    public void ShowsNone(string alias)
    {
        using var json = Page();
        var shown = Item(json, alias);
        (!shown.TryGetProperty("description", out var description) || description.ValueKind == JsonValueKind.Null).ShouldBeTrue(_state.Answered.Body);
    }

    [Then("the listed {string} shows the description {string}")]
    public void Shows(string alias, string description)
    {
        using var json = Page();
        Item(json, alias).GetProperty("description").GetString().ShouldBe(_words.Expand(description), _state.Answered.Body);
    }

    [Then("the page holds {int} things of a total of {int} and says more follow")]
    public void PageWithMore(int held, int total) => Counted(held, total, true);

    [Then("the page holds {int} things of a total of {int} and says no more follow")]
    public void LastPage(int held, int total) => Counted(held, total, false);

    [Then("the total of the page is {int}")]
    public void TotalIs(int total)
    {
        using var json = Page();
        json.RootElement.GetProperty("total").GetInt32().ShouldBe(total, _state.Answered.Body);
    }

    [Then("the answer carries no code {word}")]
    public void CarriesNoCode(string code) => _state.Answered.Body.ShouldNotContain(code, Case.Sensitive, _state.Answered.Body);

    private void Counted(int held, int total, bool more)
    {
        using var json = Page();
        json.RootElement.GetProperty("items").GetArrayLength().ShouldBe(held, _state.Answered.Body);
        json.RootElement.GetProperty("total").GetInt32().ShouldBe(total, _state.Answered.Body);
        json.RootElement.GetProperty("hasMore").GetBoolean().ShouldBe(more, _state.Answered.Body);
    }

    // A whole page: the status is 200 and, for a list whose answer is an object, the page ended with no error. A list whose answer is the list itself (an
    // array: the list states it by holding no member for its things) carries no member to hold an error, so its status is the whole check.
    private JsonDocument Page()
    {
        _state.Answered.Status.ShouldBe(200, _state.Answered.Body);
        var json = _state.Answered.Json();
        (Searched.AnswersTheListItself
            || !json.RootElement.TryGetProperty("error", out var error)
            || error.ValueKind == JsonValueKind.Null).ShouldBeTrue(_state.Answered.Body);
        return json;
    }

    private bool Holds(JsonDocument json) => Listed(json).Any(IsFixture);

    private DomainList Searched => _lists.Searched
        ?? throw new InvalidOperationException("The scenario reads a list's answer before a step that asked a list.");

    // The listed things of the last answer, where the searched list keeps them.
    private IEnumerable<JsonElement> Listed(JsonDocument json) => Searched.Items(json.RootElement);

    // The permission list shows each name behind the tenant's organization prefix, when the tenant has one.
    private bool IsFixture(JsonElement item)
    {
        var name = Searched.KeyOf(item);
        return string.Equals(name, _lists.Fixture, StringComparison.Ordinal)
            || (string.Equals(_lists.Searched?.Key, "permissions", StringComparison.Ordinal) && name.EndsWith($":{_lists.Fixture}", StringComparison.Ordinal));
    }

    private JsonElement Item(JsonDocument json, string alias) => Listed(json)
        .Single(item => string.Equals(Searched.KeyOf(item), _lists.Thing(alias).Name, StringComparison.Ordinal));
}
