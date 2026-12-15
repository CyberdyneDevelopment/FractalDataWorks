using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>
/// The steps of the lists that meet a workspace or connection with no implementation row (FDW-8294). The fixture damages one of each before the run; the run
/// gives their names and the workspace's id in its environment.
/// </summary>
[Binding]
internal sealed class DamagedMemberSteps
{
    private const string DamagedWorkspace = "FDW_SCENARIO_DAMAGED_WORKSPACE";
    private const string DamagedWorkspaceId = "FDW_SCENARIO_DAMAGED_WORKSPACE_ID";
    private const string DamagedConnectionId = "FDW_SCENARIO_DAMAGED_CONNECTION_ID";

    private readonly ScenarioState _state;
    private readonly ConfigurationListState _lists;

    public DamagedMemberSteps(ScenarioState state, ConfigurationListState lists)
    {
        _state = state;
        _lists = lists;
    }

    [When("a person who holds no permission searches the workspace list for the name of the damaged workspace taking {int} with the total")]
    public async Task SearchDamagedAsNobody(int take) => _state.Last = await ConfigurationListCalls.Search(
        _state, Permission.None, "workspace", ScenarioHost.Required(DamagedWorkspace), null, 0, take, true, CancellationToken.None).ConfigureAwait(false);

    [When("a person who holds no permission asks the workspace list for the damaged workspace by its id with the total")]
    public async Task AskDamagedByIdAsNobody() => _state.Last = await ConfigurationListCalls.ByIds(
        _state, Permission.None, "workspace", [ScenarioHost.Required(DamagedWorkspaceId)], 0, 5, CancellationToken.None).ConfigureAwait(false);

    [When("the person searches the workspace list for the name of the damaged workspace")]
    public async Task SearchDamaged() => _state.Last = await ConfigurationListCalls.Search(
        _state, Permission.Configure, "workspace", ScenarioHost.Required(DamagedWorkspace), null, null, null, false, CancellationToken.None).ConfigureAwait(false);

    [When("the person asks the workspace list for {string}, {string} and the damaged workspace by their ids, taking {int} with the total")]
    public Task AskFirstPage(string first, string second, int take) => AskByIds(first, second, 0, take);

    [When("the person asks the workspace list for {string}, {string} and the damaged workspace by their ids, skipping {int} and taking {int} with the total")]
    public Task AskLaterPage(string first, string second, int skip, int take) => AskByIds(first, second, skip, take);

    [Given("the connections {string} and {string} carry the fixture tag")]
    public async Task Tag(string first, string second)
    {
        foreach (var alias in new[] { first, second })
        {
            var id = await IdOf("connection", alias).ConfigureAwait(false);
            await ConfigurationListCalls.LinkFixtureTag(_state, "Connection", id, CancellationToken.None).ConfigureAwait(false);
            _lists.TagLinks.Add(("Connection", id));
        }
    }

    // The damaged connection carries the fixture tag before the run; this scenario takes it off, and the hook puts it back.
    [Given("the damaged connection does not carry the fixture tag")]
    public async Task UntagDamaged()
    {
        var id = ScenarioHost.Required(DamagedConnectionId);
        await ConfigurationListCalls.UnlinkFixtureTag(_state, "Connection", id, CancellationToken.None).ConfigureAwait(false);
        _lists.TagLinksToRestore.Add(("Connection", id));
    }

    [When("the person asks the connection list for the fixture tag taking {int}")]
    public async Task AskTagged(int take) => _state.Last = await ConfigurationListCalls.Tagged(
        _state, "connection", 0, take, CancellationToken.None).ConfigureAwait(false);

    [When("the person asks the connection list for the fixture tag skipping {int} and taking {int}")]
    public async Task AskTaggedLater(int skip, int take) => _state.Last = await ConfigurationListCalls.Tagged(
        _state, "connection", skip, take, CancellationToken.None).ConfigureAwait(false);

    private async Task AskByIds(string first, string second, int skip, int take)
    {
        List<string> ids =
        [
            await IdOf("workspace", first).ConfigureAwait(false),
            await IdOf("workspace", second).ConfigureAwait(false),
            ScenarioHost.Required(DamagedWorkspaceId),
        ];
        _state.Last = await ConfigurationListCalls.ByIds(_state, Permission.Configure, "workspace", ids, skip, take, CancellationToken.None).ConfigureAwait(false);
    }

    // A thing the scenario made, read by its name for its id.
    private async Task<string> IdOf(string kind, string alias)
    {
        var read = await ConfigurationListCalls.Read(_state, kind, _lists.Thing(alias).Name, CancellationToken.None).ConfigureAwait(false);
        read.Status.ShouldBe(200, read.Body);
        using var json = read.Json();
        return json.RootElement.GetProperty("id").GetString()
            ?? throw new InvalidOperationException($"The {kind} '{alias}' was read with no id.");
    }
}
