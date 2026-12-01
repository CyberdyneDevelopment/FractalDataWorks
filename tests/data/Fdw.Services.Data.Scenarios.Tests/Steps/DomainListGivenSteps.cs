using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>The steps that set up what a domain list scenario searches: the things it makes and the things the fixture prepared.</summary>
[Binding]
internal sealed class DomainListGivenSteps
{
    private const string PartLengthVariable = "FDW_SCENARIO_PART_LENGTH";

    private readonly ScenarioState _state;
    private readonly DomainListState _lists;
    private readonly DescriptionSearchState _words;

    public DomainListGivenSteps(ScenarioState state, DomainListState lists, DescriptionSearchState words)
    {
        _state = state;
        _lists = lists;
        _words = words;
    }

    [Given("a person who may read and change the things the domain lists show")]
    public void PersonOfTheLists() => _state.Person = Permission.Lists;

    [Given("in the {string} list a thing {string} with no description")]
    public Task Undescribed(string list, string alias) => Make(list, alias, null, null, null, null);

    [Given("in the {string} list a thing {string} with the description {string}")]
    public Task Described(string list, string alias, string description) => Make(list, alias, null, _words.Expand(description), null, null);

    [Given("in the {string} list a thing {string} with the display name {string}")]
    public Task Shown(string list, string alias, string displayName) => Make(list, alias, _words.Expand(displayName), null, null, null);

    [Given("in the {string} list a thing {string} whose parameter is described as {string}")]
    public Task ParameterDescribed(string list, string alias, string parameter) => Make(list, alias, null, null, _words.Expand(parameter), null);

    [Given("in the {string} list a thing {string} with the description {string} whose parameter is described as {string}")]
    public Task BothDescribed(string list, string alias, string description, string parameter) =>
        Make(list, alias, null, _words.Expand(description), _words.Expand(parameter), null);

    // One unbroken run of letters fills the first part to the host's part length, so the second part begins at the first word of the rest.
    [Given(@"^in the ""(.*)"" list a thing ""(.*)"" whose description fills its first part from \{head\} and then reads ""(.*)""$")]
    public Task TwoParts(string list, string alias, string rest)
    {
        var length = int.Parse(ScenarioHost.Required(PartLengthVariable), CultureInfo.InvariantCulture);
        var head = _words.Word("head");
        var first = head + new string('a', length - head.Length);
        return Make(list, alias, null, first + _words.Expand(rest), null, first);
    }

    [Given("{string} in the {string} list carries the fixture tag")]
    public Task Tagged(string alias, string list)
    {
        var thing = _lists.Thing(alias);
        return string.Equals(thing.List.Key, list, StringComparison.Ordinal)
            ? DomainListCalls.Tag(_state, _lists, thing, CancellationToken.None)
            : throw new InvalidOperationException($"The thing '{alias}' is in the list '{thing.List.Key}', not '{list}'.");
    }

    [Given("the thing of the {string} list whose description the fixture stored in two parts")]
    public void FixtureTwoParts(string list) =>
        _lists.FixtureName = ScenarioHost.Required($"FDW_SCENARIO_TWO_PARTS_{DomainList.Of(list).Variable}");

    [Given("the thing of the {string} list whose description the fixture broke")]
    public void FixtureBroken(string list) =>
        _lists.FixtureName = ScenarioHost.Required($"FDW_SCENARIO_BROKEN_{DomainList.Of(list).Variable}");

    [Given("a host that states no description language")]
    public void HostWithoutLanguage() => _state.UseHostWithoutLanguage = true;

    private async Task Make(string list, string alias, string? displayName, string? description, string? parameter, string? firstPart) =>
        _lists.Things[alias] = await DomainListCalls
            .Make(_state, _lists, DomainList.Of(list), displayName, description, parameter, firstPart, CancellationToken.None).ConfigureAwait(false);
}
