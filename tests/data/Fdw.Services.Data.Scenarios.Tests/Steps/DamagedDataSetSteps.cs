using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>
/// The steps of the data set list that meets a data set with no implementation row, or with a broken description (FDW-8332). The fixture damages one data set
/// and breaks another before the run; the run gives the damaged one's id, and the broken one's name, in its environment. Both names sort after the names the
/// scenarios make, so each is on the last page of a list of three.
/// </summary>
[Binding]
internal sealed class DamagedDataSetSteps
{
    private const string Routes = "/api/v1";
    private const string DamagedDataSetId = "FDW_SCENARIO_DAMAGED_DATASET_ID";
    private const string TaggedKind = "DataSet";

    private readonly ScenarioState _state;
    private readonly DescriptionSearchState _search;
    private readonly ConfigurationListState _lists;

    public DamagedDataSetSteps(ScenarioState state, DescriptionSearchState search, ConfigurationListState lists)
    {
        _state = state;
        _search = search;
        _lists = lists;
    }

    [When("the person asks the data set list for {string}, {string} and the damaged data set by their ids, taking {int}")]
    public Task AskDamagedFirst(string first, string second, int take) => AskByIds(first, second, Damaged(), null, 0, take, true);

    [When("the person asks the data set list for {string}, {string} and the damaged data set by their ids, skipping {int} and taking {int}")]
    public Task AskDamagedLater(string first, string second, int skip, int take) => AskByIds(first, second, Damaged(), null, skip, take, true);

    [When("the person asks the data set list for {string}, {string} and the damaged data set by their ids, of the kind {string}, taking {int}")]
    public Task AskDamagedKindFirst(string first, string second, string kind, int take) => AskByIds(first, second, Damaged(), kind, 0, take, true);

    [When("the person asks the data set list for {string}, {string} and the damaged data set by their ids, of the kind {string}, skipping {int} and taking {int}")]
    public Task AskDamagedKindLater(string first, string second, string kind, int skip, int take) => AskByIds(first, second, Damaged(), kind, skip, take, true);

    [Given("the data sets {string}, {string} and the damaged data set carry the fixture tag")]
    public async Task Tag(string first, string second)
    {
        List<string> ids = [await IdOf(first).ConfigureAwait(false), await IdOf(second).ConfigureAwait(false), Damaged()];
        foreach (var id in ids)
        {
            await ConfigurationListCalls.LinkFixtureTag(_state, TaggedKind, id, CancellationToken.None).ConfigureAwait(false);
            _lists.TagLinks.Add((TaggedKind, id));
        }
    }

    [When("the person asks the data set list for the fixture tag taking {int}")]
    public Task AskTagged(int take) => Ask($"tag={Uri.EscapeDataString(DomainListCalls.FixtureTag)}&skip=0&take={take}&total=true");

    [When("the person asks the data set list for the fixture tag skipping {int} and taking {int}")]
    public Task AskTaggedLater(int skip, int take) => Ask($"tag={Uri.EscapeDataString(DomainListCalls.FixtureTag)}&skip={skip}&take={take}&total=true");

    [When("the person asks the data set list for {string}, {string} and the broken data set by their ids, taking {int}")]
    public async Task AskBrokenFirst(string first, string second, int take) =>
        await AskByIds(first, second, await BrokenId().ConfigureAwait(false), null, 0, take, true).ConfigureAwait(false);

    [When("the person asks the data set list for {string}, {string} and the broken data set by their ids, skipping {int} and taking {int}")]
    public async Task AskBrokenLater(string first, string second, int skip, int take) =>
        await AskByIds(first, second, await BrokenId().ConfigureAwait(false), null, skip, take, true).ConfigureAwait(false);

    [When("the person asks the data set list for {string}, {string} and the broken data set by their ids without descriptions, skipping {int} and taking {int}")]
    public async Task AskBrokenWithoutText(string first, string second, int skip, int take) =>
        await AskByIds(first, second, await BrokenId().ConfigureAwait(false), null, skip, take, false).ConfigureAwait(false);

    private static string Damaged() => ScenarioHost.Required(DamagedDataSetId);

    private async Task AskByIds(string first, string second, string third, string? kind, int skip, int take, bool description)
    {
        var ids = new[] { await IdOf(first).ConfigureAwait(false), await IdOf(second).ConfigureAwait(false), third };
        var query = string.Join('&', ids.Select(id => $"id={Uri.EscapeDataString(id)}"));
        if (kind is not null)
            query += $"&kind={Uri.EscapeDataString(kind)}";
        query += $"&skip={skip}&take={take}&total=true";
        if (!description)
            query += "&description=false";
        await Ask(query).ConfigureAwait(false);
    }

    private async Task Ask(string query) =>
        _state.Last = await _state.SendAsAsync(Permission.Write, HttpMethod.Get, $"{Routes}/datasets?{query}", null, CancellationToken.None).ConfigureAwait(false);

    // A data set the scenario made, read by its name for its id.
    private async Task<string> IdOf(string alias)
    {
        var read = await _state.SendAsAsync(
            Permission.Write, HttpMethod.Get, $"{Routes}/datasets/{Uri.EscapeDataString(_search.DataSet(alias).Name)}", null, CancellationToken.None).ConfigureAwait(false);
        read.Status.ShouldBe(200, read.Body);
        using var json = read.Json();
        return json.RootElement.GetProperty("id").GetString()
            ?? throw new InvalidOperationException($"The data set '{alias}' was read with no id.");
    }

    // The broken data set's id, from the list searched for its name without descriptions: a read that shows its description would fail.
    private async Task<string> BrokenId()
    {
        var name = _search.BrokenName
            ?? throw new InvalidOperationException("The scenario asks for the broken data set before the step that reads which one it is.");
        var found = await _state.SendAsAsync(
            Permission.Write, HttpMethod.Get, $"{Routes}/datasets?q={Uri.EscapeDataString(name)}&match=exact&description=false", null, CancellationToken.None).ConfigureAwait(false);
        found.Status.ShouldBe(200, found.Body);
        using var json = found.Json();
        var item = json.RootElement.GetProperty("items").EnumerateArray()
            .Single(item => string.Equals(item.GetProperty("name").GetString(), name, StringComparison.Ordinal));
        return item.GetProperty("id").GetString()
            ?? throw new InvalidOperationException($"The broken data set '{name}' was listed with no id.");
    }
}
