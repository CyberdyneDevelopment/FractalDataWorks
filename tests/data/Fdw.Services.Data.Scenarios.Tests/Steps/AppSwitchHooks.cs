using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>After a switch scenario (FDW-10296), switches every app it asked for on again, whatever its outcome: the other scenarios of the feature use the same app.</summary>
[Binding]
internal sealed class AppSwitchHooks
{
    private readonly ScenarioState _state;
    private readonly AppSwitchState _switches;

    public AppSwitchHooks(ScenarioState state, AppSwitchState switches)
    {
        _state = state;
        _switches = switches;
    }

    [AfterScenario]
    public async Task SwitchOnAgain()
    {
        foreach (var (holder, app) in _switches.Asked)
        {
            var answer = await AppSwitchCalls.Set(_state, Permission.TenantAdministrator, holder, app, true, CancellationToken.None).ConfigureAwait(false);
            answer.Status.ShouldBe(200, answer.Body);
        }
    }
}
