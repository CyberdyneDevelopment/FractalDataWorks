using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>After a scope scenario (FDW-10001), deletes the thing it made. Its links to apps go with it, in the unit that deletes it.</summary>
[Binding]
internal sealed class ScopedThingHooks
{
    private readonly ScenarioState _state;
    private readonly ScopedThingState _scoped;

    public ScopedThingHooks(ScenarioState state, ScopedThingState scoped)
    {
        _state = state;
        _scoped = scoped;
    }

    [AfterScenario]
    public async Task RemoveWhatTheScenarioMade()
    {
        if (_scoped.Made is { } made)
            await ScopedThingCalls.Remove(_state, made, CancellationToken.None).ConfigureAwait(false);
    }
}
