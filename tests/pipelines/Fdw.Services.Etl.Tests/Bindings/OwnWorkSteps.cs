using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>The steps of AStandbyCopySendsOnlyItsOwnWork.feature (FDW-8432); what a scenario holds is <see cref="OwnWorkScenario"/>.</summary>
[Binding]
internal sealed class OwnWorkSteps(OwnWorkScenario scenario)
{
    [Given("the stores hold a run of {string} that another copy is running")]
    public void GivenTheOtherCopysRun(string pipeline) => scenario.OtherCopysRun(pipeline);

    [Given("this copy runs no run of its own")]
    public void GivenNoRunOfItsOwn() => scenario.NoRunOfItsOwn();

    [When("the components publisher ticks")]
    public Task WhenThePublisherTicks() => scenario.PublishOnce();

    [When("the wait reporter reports this copy's queue")]
    public Task WhenTheReporterReports() => scenario.ReportQueue();

    [Then("no components were broadcast")]
    public void ThenNothingBroadcast() => scenario.Broadcasts.ShouldBe(0);

    [Then("no wait was reported")]
    public void ThenNothingReported() => scenario.ScopesOpened.ShouldBe(0);

    [Then("the run of the other copy was not read")]
    public void ThenNotRead() => scenario.StoreReads.ShouldBe(0);
}
