using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>After a domain list scenario, removes the tag links, the things and the pipelines it made.</summary>
[Binding]
internal sealed class DomainListHooks
{
    private readonly ScenarioState _state;
    private readonly DomainListState _lists;

    public DomainListHooks(ScenarioState state, DomainListState lists)
    {
        _state = state;
        _lists = lists;
    }

    [AfterScenario(Order = 0)]
    public async Task RemoveWhatTheScenarioMade()
    {
        // The clean-up and the reach's restore run against the host the scenarios made their things on.
        _state.UseHostWithoutLanguage = false;
        foreach (var (kind, thingId) in _lists.TagLinks)
            await DomainListCalls.Untag(_state, kind, thingId, CancellationToken.None).ConfigureAwait(false);

        // The things go before the pipelines made for webhooks to start.
        foreach (var thing in _lists.Things.Values.ToArray())
            await DomainListCalls.Remove(_state, thing, CancellationToken.None).ConfigureAwait(false);

        foreach (var pipeline in _lists.StartedPipelines)
            await DomainListCalls.RemovePipeline(_state, pipeline, CancellationToken.None).ConfigureAwait(false);
    }
}
