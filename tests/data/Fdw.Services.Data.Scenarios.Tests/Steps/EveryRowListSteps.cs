using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>
/// The steps of the lists that read every row (FDW-8147). Their things come from the fixture script, which the run states through
/// <c>FDW_SCENARIO_EVERY_ROW_&lt;LIST&gt;_NAME</c> (the stored name), <c>_KEY</c> (the value the list shows it by), <c>_WORD</c> (a word of its description) and,
/// for quality rules and annotations, <c>_CONTAINED_WORD</c>; a broken thing's variables begin <c>FDW_SCENARIO_EVERY_ROW_BROKEN_</c>.
/// </summary>
[Binding]
internal sealed class EveryRowListSteps
{
    private const string Prefix = "FDW_SCENARIO_EVERY_ROW_";

    private readonly ScenarioState _state;
    private readonly DomainListState _lists;

    public EveryRowListSteps(ScenarioState state, DomainListState lists)
    {
        _state = state;
        _lists = lists;
    }

    [Given("the fixture thing of the {string} list")]
    public void Fixture(string list) => Read(list, string.Empty);

    // The script holds the table for a stated time, so the run states that it is held; nothing here can look at a lock (FDW-8484).
    [Given("the organization roles table is held by the fixture")]
    public static void OrganizationRolesHeld() => ScenarioHost.Required("FDW_SCENARIO_ORGANIZATION_ROLES_HELD");

    [Given("the broken fixture thing of the {string} list")]
    public void BrokenFixture(string list) => Read(list, "BROKEN_");

    [When("the person lists the {string} list")]
    public async Task List(string list)
    {
        _lists.Searched = DomainList.Of(list);
        _state.Last = await DomainListCalls.List(_state, Reader(_lists.Searched, Permission.Lists), _lists.Searched, CancellationToken.None).ConfigureAwait(false);
    }

    [When("the person searches the {string} list for the stored name of its fixture thing")]
    public Task SearchStoredName(string list) => Ask(Permission.Lists, list, _lists.StoredName, null);

    [When("the person searches the {string} list for a word of its fixture thing's description")]
    public Task SearchWord(string list) => AskWord(Permission.Lists, list, "WORD", null);

    [When("the person searches the {string} list for a word of its fixture thing's description matching {string}")]
    public Task SearchWordMatching(string list, string match) => AskWord(Permission.Lists, list, "WORD", match);

    [When("the person searches the {string} list for a word of the description of what its fixture thing contains")]
    public Task SearchContainedWord(string list) => AskWord(Permission.Lists, list, "CONTAINED_WORD", null);

    [When("a person of another tenant searches the {string} list for a word of its fixture thing's description")]
    public Task SearchWordAsOtherTenant(string list) => AskWord(Permission.OtherTenantLists, list, "WORD", null);

    private void Read(string list, string which)
    {
        var variable = DomainList.Of(list).Variable;
        _lists.FixtureName = ScenarioHost.Required($"{Prefix}{which}{variable}_KEY");
        _lists.FixtureStoredName = ScenarioHost.Required($"{Prefix}{which}{variable}_NAME");
    }

    private Task AskWord(Permission person, string list, string word, string? match)
    {
        _lists.SearchedWord = ScenarioHost.Required($"{Prefix}{DomainList.Of(list).Variable}_{word}");
        return Ask(person, list, _lists.Word, match);
    }

    private async Task Ask(Permission person, string list, string text, string? match)
    {
        _lists.Searched = DomainList.Of(list);
        _state.Last = await DomainListCalls.Search(
            _state, Reader(_lists.Searched, person), _lists.Searched, text, match, null, null, false, null, CancellationToken.None).ConfigureAwait(false);
    }

    // Who reads the list: the person the step states, except for a list only a platform administrator reads, which the secrets person reads.
    private static Permission Reader(DomainList list, Permission person) => list.ReadByPlatformAdministrator ? Permission.Secrets : person;
}
