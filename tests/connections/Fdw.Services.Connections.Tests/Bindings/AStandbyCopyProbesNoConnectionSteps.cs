using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Connections.Tests.Bindings;

/// <summary>The steps of AStandbyCopyProbesNoConnection.feature (FDW-8432); what a scenario holds is <see cref="AStandbyCopyProbesNoConnectionScenario"/>.</summary>
[Binding]
internal sealed class AStandbyCopyProbesNoConnectionSteps(AStandbyCopyProbesNoConnectionScenario scenario)
{
    [Given("a connection {string} that is checked at start and on every scan, whose probe answers healthy")]
    public void GivenAConnection(string name) => scenario.Connection(name);

    [Given("the copy's role says live at start and at the first scan, and standby after them")]
    public void GivenLiveThenStandby() => scenario.Role = new ScriptedSlotRole(
        AStandbyCopyProbesNoConnectionScenario.Live(), AStandbyCopyProbesNoConnectionScenario.Live(), AStandbyCopyProbesNoConnectionScenario.Standby());

    [Given("the copy's role says standby")]
    public void GivenStandby() => scenario.Role = new ScriptedSlotRole(AStandbyCopyProbesNoConnectionScenario.Standby());

    [Given("the copy's role cannot be read")]
    public void GivenUnknown() => scenario.Role = new ScriptedSlotRole(AStandbyCopyProbesNoConnectionScenario.Unknown());

    [Given("the copy's role says standby at start, live at the first scan, and standby after them")]
    public void GivenStandbyLiveStandby() => scenario.Role = new ScriptedSlotRole(
        AStandbyCopyProbesNoConnectionScenario.Standby(), AStandbyCopyProbesNoConnectionScenario.Live(), AStandbyCopyProbesNoConnectionScenario.Standby());

    [Given("the host declares no slot file")]
    public void GivenNoSlotFile() => scenario.Role = ScriptedSlotRole.OfAHostWithNoSlotFile();

    [When("the health monitor has run its start and its first scan")]
    public Task WhenItRuns() => scenario.RunStartAndFirstScan();

    [Then("{string} was probed {int} time(s)")]
    public void ThenProbed(string name, int times) => scenario.Probes.ShouldBe(times, $"{name} was probed {scenario.Probes} times");

    [Then("{int} health check(s) of {string} were/was recorded")]
    public void ThenRecorded(int count, string name) => scenario.Recorded(name).ShouldBe(count);

    [Then("{string} was probed at least {int} times")]
    public void ThenProbedAtLeast(string name, int times) => scenario.Probes.ShouldBeGreaterThanOrEqualTo(times, $"{name} was probed {scenario.Probes} times");

    [Then("the monitor skipped no pass")]
    public void ThenSkippedNone()
    {
        scenario.Logged(AStandbyCopyProbesNoConnectionScenario.SkippedStandbyEvent).ShouldBe(0);
        scenario.Logged(AStandbyCopyProbesNoConnectionScenario.SkippedUnknownEvent).ShouldBe(0);
    }

    [Then("no connection was probed")]
    public void ThenNothingProbed() => scenario.Probes.ShouldBe(0);

    [Then("no health check was recorded")]
    public void ThenNothingRecorded() => scenario.RecordedAll.ShouldBe(0);

    [Then("the monitor said for every pass that it skipped it because the copy is standby")]
    public void ThenSkippedStandby() => scenario.Logged(AStandbyCopyProbesNoConnectionScenario.SkippedStandbyEvent).ShouldBe(scenario.Role!.Asked);

    [Then("the monitor said for every pass that it skipped it because the role is unknown")]
    public void ThenSkippedUnknown() => scenario.Logged(AStandbyCopyProbesNoConnectionScenario.SkippedUnknownEvent).ShouldBe(scenario.Role!.Asked);
}
