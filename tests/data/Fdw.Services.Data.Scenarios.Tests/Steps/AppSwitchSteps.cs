using System;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>The steps that switch an app of the scenarios' tenant or of its organization off and on (FDW-10296), as the seeded tenant administrator.</summary>
[Binding]
internal sealed class AppSwitchSteps
{
    private const string Holders = "(tenant|organization)";

    private readonly ScenarioState _state;
    private readonly AppSwitchState _switches;

    public AppSwitchSteps(ScenarioState state, AppSwitchState switches)
    {
        _state = state;
        _switches = switches;
    }

    [Given($"^the app \"([^\"]*)\" is switched (on|off) for the scenario {Holders}$")]
    [When($"^the app \"([^\"]*)\" is switched (on|off) for the scenario {Holders}$")]
    public async Task Switched(string app, string to, string holder)
    {
        _switches.Asked.Add((Holder(holder), app));
        var answer = await AppSwitchCalls.Set(_state, Permission.TenantAdministrator, Holder(holder), app, IsOn(to), CancellationToken.None).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
        using var json = answer.Json();
        json.RootElement.GetProperty("enabled").GetBoolean().ShouldBe(IsOn(to), answer.Body);
    }

    [When($"^the app \"([^\"]*)\" is asked on for the scenario {Holders}$")]
    public async Task AskedOn(string app, string holder) =>
        _state.Last = await AppSwitchCalls.Set(_state, Permission.TenantAdministrator, Holder(holder), app, true, CancellationToken.None).ConfigureAwait(false);

    [When($"^the app \"([^\"]*)\" is asked for the scenario {Holders} with no word on whether it goes on or off$")]
    public async Task AskedWithoutWord(string app, string holder)
    {
        _switches.Asked.Add((Holder(holder), app));
        _state.Last = await AppSwitchCalls.Set(_state, Permission.TenantAdministrator, Holder(holder), app, null, CancellationToken.None).ConfigureAwait(false);
    }

    [When($"^a person who may not switch apps asks the app \"([^\"]*)\" off for the scenario {Holders}$")]
    public async Task AskedByAnother(string app, string holder)
    {
        _switches.Asked.Add((Holder(holder), app));
        _state.Last = await AppSwitchCalls.Set(_state, Permission.Read, Holder(holder), app, false, CancellationToken.None).ConfigureAwait(false);
    }

    [Then($"^the scenario {Holders} has the app \"([^\"]*)\" (on|off)$")]
    public async Task Has(string holder, string app, string to) =>
        (await AppSwitchCalls.IsOn(_state, Holder(holder), app, CancellationToken.None).ConfigureAwait(false)).ShouldBe(IsOn(to));

    [Then("^the scenario organization is not offered the app \"([^\"]*)\"$")]
    public async Task NotOffered(string app) =>
        (await AppSwitchCalls.IsOn(_state, AppHolder.Organization, app, CancellationToken.None).ConfigureAwait(false)).ShouldBeNull();

    [Then("^the tenant administrator's own apps (hold|do not hold) \"([^\"]*)\"$")]
    public async Task Own(string holds, string app) =>
        (await AppSwitchCalls.IsOwn(_state, app, CancellationToken.None).ConfigureAwait(false)).ShouldBe(string.Equals(holds, "hold", StringComparison.Ordinal));

    private static AppHolder Holder(string word) => string.Equals(word, "tenant", StringComparison.Ordinal) ? AppHolder.Tenant : AppHolder.Organization;

    private static bool IsOn(string word) => string.Equals(word, "on", StringComparison.Ordinal);
}
