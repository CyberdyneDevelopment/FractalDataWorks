using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>Removes the abstract data store a scenario made (FDW-8723), whether or not it was connected.</summary>
[Binding]
internal sealed class AbstractDataStoreHooks
{
    private readonly ScenarioState _state;
    private readonly AbstractDataStoreState _store;

    public AbstractDataStoreHooks(ScenarioState state, AbstractDataStoreState store)
    {
        _state = state;
        _store = store;
    }

    [AfterScenario("@FDW-8723")]
    public async Task RemoveWhatTheScenarioMade()
    {
        if (_store.Name is { } name)
            await AbstractDataStoreCalls.Remove(_state, name, CancellationToken.None).ConfigureAwait(false);
    }
}
