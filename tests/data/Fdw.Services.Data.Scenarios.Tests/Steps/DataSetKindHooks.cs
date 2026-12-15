using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

[Binding]
internal sealed class DataSetKindHooks
{
    private readonly ScenarioState _state;
    private readonly DataSetKindState _kinds;

    public DataSetKindHooks(ScenarioState state, DataSetKindState kinds)
    {
        _state = state;
        _kinds = kinds;
    }

    [AfterScenario]
    public async Task RemoveWhatTheScenarioMade()
    {
        // The data set goes first, since it reads the store; the store goes even when removing the data set failed.
        try
        {
            if (_kinds.Name is { } name)
                await DataSetKindCalls.Remove(_state, name, CancellationToken.None).ConfigureAwait(false);
        }
        finally
        {
            if (_kinds.RegionsStore is { } store)
                await DataSetKindCalls.RemoveStore(_state, store, CancellationToken.None).ConfigureAwait(false);
        }
    }
}
