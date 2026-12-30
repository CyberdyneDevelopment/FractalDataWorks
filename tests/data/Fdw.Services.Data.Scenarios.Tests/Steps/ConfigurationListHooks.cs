using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>After a configuration list search scenario, removes the tag links, the things it made and then the policies their rules fired. The search reach is put back by the description search hook.</summary>
[Binding]
internal sealed class ConfigurationListHooks
{
    private readonly ScenarioState _state;
    private readonly ConfigurationListState _lists;

    public ConfigurationListHooks(ScenarioState state, ConfigurationListState lists)
    {
        _state = state;
        _lists = lists;
    }

    [AfterScenario]
    public async Task RemoveWhatTheScenarioMade()
    {
        foreach (var (kind, id) in _lists.TagLinks)
            await ConfigurationListCalls.UnlinkFixtureTag(_state, kind, id, CancellationToken.None).ConfigureAwait(false);

        foreach (var (kind, id) in _lists.TagLinksToRestore)
            await ConfigurationListCalls.LinkFixtureTag(_state, kind, id, CancellationToken.None).ConfigureAwait(false);

        foreach (var made in _lists.Things.Values)
            await ConfigurationListCalls.Remove(_state, made.Kind, made.Name, CancellationToken.None).ConfigureAwait(false);

        foreach (var policy in _lists.Policies)
            await ConfigurationListCalls.RemovePolicy(_state, policy, CancellationToken.None).ConfigureAwait(false);
    }
}
