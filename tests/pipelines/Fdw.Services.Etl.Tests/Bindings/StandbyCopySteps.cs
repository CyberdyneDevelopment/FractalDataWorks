using System.Linq;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of AStandbyCopyTakesUpNoStoredRun.feature and AStandbyCopySweepsNoLapsedClaim.feature (FDW-8432); what a scenario holds is
/// <see cref="StandbyCopyScenario"/>.
/// </summary>
[Binding]
internal sealed class StandbyCopySteps(StandbyCopyScenario scenario)
{
    [Given("a run of {string} stored for this host, waiting to start")]
    public void GivenAStoredRun(string pipeline) => scenario.StoredRun(pipeline);

    [Given("the copy's role says live")]
    public void GivenLive() => scenario.Role = new StandbyCopyScenario.ScriptedRole(StandbyCopyScenario.Live());

    [Given("the copy's role says standby")]
    public void GivenStandby() => scenario.Role = new StandbyCopyScenario.ScriptedRole(StandbyCopyScenario.Standby());

    [Given("the host declares no slot file")]
    public void GivenNoSlotFile() => scenario.Role = StandbyCopyScenario.ScriptedRole.OfAHostWithNoSlotFile();

    [Given("the copy's role cannot be read")]
    public void GivenUnknown() => scenario.Role = new StandbyCopyScenario.ScriptedRole(StandbyCopyScenario.Unknown());

    [Given("the copy's role says live at the first two sweeps, and standby after them")]
    public void GivenLiveTwice() => scenario.Role = new StandbyCopyScenario.ScriptedRole(
        StandbyCopyScenario.Live(), StandbyCopyScenario.Live(), StandbyCopyScenario.Standby());

    [Given("the copy's role says standby at the first sweep, live at the second, and standby after them")]
    public void GivenStandbyLiveStandby() => scenario.Role = new StandbyCopyScenario.ScriptedRole(
        StandbyCopyScenario.Standby(), StandbyCopyScenario.Live(), StandbyCopyScenario.Standby());

    [When("the run executor starts")]
    public Task WhenTheExecutorStarts() => scenario.StartExecutor();

    [When("the sweep has run twice")]
    public Task WhenTheSweepRunsTwice() => scenario.RunSweepTwice();

    [Then("the stored runs were read once")]
    public void ThenReadOnce() => scenario.StoreReads.ShouldBe(1);

    [Then("the stored runs were not read")]
    public void ThenNotRead() => scenario.StoreReads.ShouldBe(0);

    [Then("the run of {string} is taken up to start again")]
    public void ThenTakenUp(string pipeline) => scenario.TakenUp.Select(r => r.PipelineName).ShouldBe([pipeline]);

    [Then("no run is taken up")]
    public void ThenNoneTakenUp() => scenario.TakenUp.ShouldBeEmpty();

    [Then("the executor said it took up nothing because the copy is standby")]
    public void ThenSaidStandby() => scenario.Logged(StandbyCopyScenario.TookUpNoneStandbyEvent).ShouldBe(1);

    [Then("the executor said it took up nothing because the role is unknown")]
    public void ThenSaidUnknown() => scenario.Logged(StandbyCopyScenario.TookUpNoneUnknownEvent).ShouldBe(1);

    [Then("the claim procedure was asked for the lapsed claims {int} time(s)")]
    public void ThenSwept(int times) => scenario.Sweeps.ShouldBe(times);

    [Then("the claim procedure was asked for the lapsed claims at least {int} times")]
    public void ThenSweptAtLeast(int times) => scenario.Sweeps.ShouldBeGreaterThanOrEqualTo(times);

    [Then("the claim procedure was not asked for the lapsed claims")]
    public void ThenNotSwept() => scenario.Sweeps.ShouldBe(0);

    [Then("the sweep said for every pass that it skipped it because the copy is standby")]
    public void ThenSweepSaidStandby() => scenario.Logged(StandbyCopyScenario.SkippedStandbyEvent).ShouldBe(scenario.Role!.Asked);

    [Then("the sweep said for every pass that it skipped it because the role is unknown")]
    public void ThenSweepSaidUnknown() => scenario.Logged(StandbyCopyScenario.SkippedUnknownEvent).ShouldBe(scenario.Role!.Asked);
}
