using Reqnroll;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>The steps of ExecutionMonitorRunSweep.feature (FDW-9502); the state of a scenario is held by <see cref="ExecutionMonitorRunSweepScenario"/>.</summary>
[Binding]
internal sealed class ExecutionMonitorRunSweepSteps(ExecutionMonitorRunSweepScenario scenario)
{
    [Given("a pipeline watched by an ExecutionMonitor that fires when a run overruns {int} seconds")]
    public void APipelineIsWatched(int seconds) => scenario.Watched(seconds);

    [Given("a run of the pipeline started {int} seconds ago and has not ended")]
    public void ARunStarted(int seconds) => scenario.RunStarted(seconds);

    [When("a copy whose role says standby runs its sweep")]
    public Task AStandbyCopySweeps() => scenario.OneSweep(live: false);

    [When("a copy whose role says live runs its sweep")]
    public Task ALiveCopySweeps() => scenario.OneSweep(live: true);

    [When("the roles swap, and the other copy, now live, runs its sweep")]
    public Task TheOtherCopySweeps() => scenario.OneSweep(live: true);

    [Then("the sweep read no watched pipeline")]
    public void NoneWasRead() => Assert.Equal(0, scenario.SubjectsRead);

    [Then("the pipeline was measured {int} time(s)")]
    public void ItWasMeasured(int times) => Assert.Equal(times, scenario.Measured);

    [Then("the ExecutionMonitor's policy acted {int} time(s)")]
    public void ThePolicyActed(int times) => Assert.Equal(times, scenario.PolicyActed);
}
