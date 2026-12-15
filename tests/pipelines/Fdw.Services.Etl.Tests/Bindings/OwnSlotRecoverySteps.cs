using System.Threading.Tasks;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Reqnroll;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>The steps of ACopyTakesUpOnlyItsOwnSlotsRuns.feature (FDW-8432); what a scenario holds is <see cref="OwnSlotRecoveryScenario"/>.</summary>
[Binding]
internal sealed class OwnSlotRecoverySteps(OwnSlotRecoveryScenario scenario)
{
    [Given("this copy runs on slot {string}")]
    public void GivenOnSlot(string slot)
    {
        scenario.Slot = slot;
        scenario.SlotStated = true;
    }

    [Given("this copy runs on no slot")]
    public void GivenOnNoSlot()
    {
        scenario.Slot = null;
        scenario.SlotStated = true;
    }

    [Given("a stored run of {string} waiting to start, accepted on slot {string}")]
    public void GivenWaitingOnSlot(string pipeline, string slot) => scenario.StoredRun(pipeline, ExecutionStateTypes.Scheduled, slot);

    [Given("a stored run of {string} running when its host stopped, accepted on slot {string}")]
    public void GivenRunningOnSlot(string pipeline, string slot) => scenario.StoredRun(pipeline, ExecutionStateTypes.Running, slot);

    [Given("a stored run of {string} waiting to start, with no slot recorded")]
    public void GivenWaitingWithNoSlot(string pipeline) => scenario.StoredRun(pipeline, ExecutionStateTypes.Scheduled, null);

    [When("the copy recovers its stored runs")]
    public Task WhenItRecovers() => scenario.Recover();

    [Then("{string} is taken up")]
    public void ThenTakenUp(string pipeline) => scenario.TakenUp.ShouldBe([pipeline]);

    [Then("the copy takes up no run")]
    public void ThenNoneTakenUp() => scenario.TakenUp.ShouldBeEmpty();

    [Then("no stored run was removed")]
    public void ThenNothingRemoved() => scenario.Writes.ShouldBe(0);

    [Then("the copy said it left the run because slot {string} accepted it")]
    public void ThenSaidOtherSlot(string slot) => scenario.Logged(OwnSlotRecoveryScenario.OtherSlotEvent).ShouldBe(1, $"slot {slot}");

    [Then("the copy said it left the run because its slot is not recorded")]
    public void ThenSaidNoSlot() => scenario.Logged(OwnSlotRecoveryScenario.NoSlotEvent).ShouldBe(1);
}
