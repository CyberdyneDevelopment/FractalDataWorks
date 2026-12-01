using System;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>The steps that search and change in a domain list scenario.</summary>
[Binding]
internal sealed class DomainListWhenSteps
{
    private const string PermissionVariable = "FDW_SCENARIO_PERMISSION";
    private const string PermissionWordVariable = "FDW_SCENARIO_PERMISSION_WORD";
    private const int BoundaryRun = 10;

    private readonly ScenarioState _state;
    private readonly DomainListState _lists;
    private readonly DescriptionSearchState _words;

    public DomainListWhenSteps(ScenarioState state, DomainListState lists, DescriptionSearchState words)
    {
        _state = state;
        _lists = lists;
        _words = words;
    }

    [When("the person searches the {string} list for {string}")]
    public Task Search(string list, string text) => Ask(list, _words.Expand(text), null);

    [When("the person searches the {string} list for {string} matching {string}")]
    public Task SearchMatching(string list, string text, string match) => Ask(list, _words.Expand(text), match);

    [When("the person searches the {string} list for the name of {string}")]
    public Task SearchName(string list, string alias) => Ask(list, _lists.Thing(alias).Name, null);

    [When("the person searches the {string} list for the name of the broken thing")]
    public Task SearchBroken(string list) => Ask(list, _lists.Fixture, null);

    [When("the person searches the {string} list for the name of the fixture permission")]
    public Task SearchPermissionName(string list)
    {
        _lists.FixtureName = ScenarioHost.Required(PermissionVariable);
        return Ask(list, _lists.Fixture, null);
    }

    [When("the person searches the {string} list for a word of the fixture permission's description")]
    public Task SearchPermissionWord(string list)
    {
        _lists.FixtureName = ScenarioHost.Required(PermissionVariable);
        return Ask(list, ScenarioHost.Required(PermissionWordVariable), null);
    }

    [When("the person searches the {string} list for the first part of {string} matching {string}")]
    public Task SearchFirstPart(string list, string alias, string match) => Ask(list, FirstPart(alias), match);

    [When("the person searches the {string} list for the text across the first boundary of {string}")]
    public Task SearchAcross(string list, string alias)
    {
        var first = FirstPart(alias);
        var description = _lists.Thing(alias).Description!;
        return Ask(list, string.Concat(first.AsSpan(first.Length - BoundaryRun), description.AsSpan(first.Length, BoundaryRun)), null);
    }

    [When("the person searches the {string} list for the start of the second part matching {string}")]
    public Task SearchSecondPart(string list, string match) => Ask(list, FixturePart("SECOND", list), match);

    [When("the person searches the {string} list for the first part of the fixture's description matching {string}")]
    public Task SearchFixtureFirstPart(string list, string match) => Ask(list, FixturePart("FIRST", list), match);

    [When("the person searches the {string} list for the text across the fixture's boundary matching {string}")]
    public Task SearchFixtureAcross(string list, string match)
    {
        var first = FixturePart("FIRST", list);
        var second = FixturePart("SECOND", list);
        return Ask(list, string.Concat(first.AsSpan(Math.Max(0, first.Length - BoundaryRun)), second.AsSpan(0, Math.Min(BoundaryRun, second.Length))), match);
    }

    [When("the person searches the {string} list for {string} taking {int} with the total")]
    public Task SearchPage(string list, string text, int take) => AskPage(list, _words.Expand(text), 0, take, null);

    [When("the person searches the {string} list for {string} skipping {int} and taking {int} with the total")]
    public Task SearchLaterPage(string list, string text, int skip, int take) => AskPage(list, _words.Expand(text), skip, take, null);

    [When("the person searches the {string} list for {string} under the fixture tag with the total")]
    public Task SearchTagged(string list, string text) => AskPage(list, _words.Expand(text), null, null, DomainListCalls.FixtureTag);

    [When("a person of another tenant searches the {string} list for {string}")]
    public async Task SearchAsOtherTenant(string list, string text)
    {
        _lists.Searched = DomainList.Of(list);
        _state.Last = await DomainListCalls.Search(
            _state, Permission.OtherTenantLists, _lists.Searched, _words.Expand(text), null, null, null, false, null, CancellationToken.None).ConfigureAwait(false);
    }

    [When("the person changes the description of {string} in the {string} list to {string}")]
    public Task Change(string alias, string list, string description)
    {
        var thing = _lists.Thing(alias);
        return string.Equals(thing.List.Key, list, StringComparison.Ordinal)
            ? DomainListCalls.Describe(_state, _lists, thing, _words.Expand(description), CancellationToken.None)
            : throw new InvalidOperationException($"The thing '{alias}' is in the list '{thing.List.Key}', not '{list}'.");
    }

    private async Task Ask(string list, string text, string? match)
    {
        _lists.Searched = DomainList.Of(list);
        _state.Last = await DomainListCalls.Search(
            _state, _lists.Searched.Person, _lists.Searched, text, match, null, null, false, null, CancellationToken.None).ConfigureAwait(false);
    }

    private async Task AskPage(string list, string text, int? skip, int? take, string? tag)
    {
        _lists.Searched = DomainList.Of(list);
        _state.Last = await DomainListCalls.Search(
            _state, _lists.Searched.Person, _lists.Searched, text, null, skip, take, true, tag, CancellationToken.None).ConfigureAwait(false);
    }

    // A part of the description the fixture stored in two, as the run states it for the list.
    private static string FixturePart(string which, string list) =>
        ScenarioHost.Required($"FDW_SCENARIO_TWO_PARTS_{which}_{DomainList.Of(list).Variable}");

    private string FirstPart(string alias) =>
        _lists.Thing(alias).FirstPart ?? throw new InvalidOperationException($"The thing '{alias}' was not given a description of two parts.");
}
