using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>Steps for a maintenance pipeline that a schedule runs.</summary>
[Binding]
internal sealed class MaintenanceSteps
{
    private const string Completed = "Completed";

    // The record that holds the steps without a stage number.
    private const string NoStage = "No stage";

    private readonly ScenarioState _state;
    private readonly MaintenanceState _maintenance;

    public MaintenanceSteps(ScenarioState state, MaintenanceState maintenance)
    {
        _state = state;
        _maintenance = maintenance;
    }

    [Given("a person of the global tenant who may maintain data stores")]
    public void PersonOfTheGlobalTenant() => _maintenance.Person = Permission.MaintainGlobal;

    [Given("a person of another tenant who may maintain data stores")]
    public void PersonOfAnotherTenant() => _maintenance.Person = Permission.Maintain;

    [Given("the maintenance table holds {int} {string} rows and {int} {string} rows")]
    [Then("the maintenance table still holds {int} {string} rows and {int} {string} rows")]
    public async Task TableHolds(int first, string firstKind, int second, string secondKind)
    {
        (await MaintenanceCalls.Rows(_state, firstKind, CancellationToken.None).ConfigureAwait(false)).ShouldBe(first, firstKind);
        (await MaintenanceCalls.Rows(_state, secondKind, CancellationToken.None).ConfigureAwait(false)).ShouldBe(second, secondKind);
    }

    [Given("a maintenance pipeline that purges the old rows and then updates the statistics of the table")]
    public async Task PipelineThatPurgesAndUpdates() => await MakePipeline(
        MaintenanceBodies.PurgeAndStatistics(_maintenance.Pipeline, await Organization().ConfigureAwait(false), _maintenance.Person)).ConfigureAwait(false);

    [Given("a maintenance pipeline that purges the old rows of the data store a run parameter gives")]
    public async Task PipelineWithAGivenStore() => await MakePipeline(
        MaintenanceBodies.PurgeOfAGivenStore(_maintenance.Pipeline, await Organization().ConfigureAwait(false), _maintenance.Person)).ConfigureAwait(false);

    [When("a schedule of the maintenance pipeline fires")]
    public Task ScheduleFires() => MakeScheduleAndWait(null);

    [When("a schedule that gives the pipeline the platform's store fires")]
    public Task ScheduleWithTheStoreFires() => MakeScheduleAndWait(MaintenanceBodies.PlatformStore);

    [Then("the schedule started a run that ends Completed")]
    public async Task RunEndsCompleted()
    {
        var fire = _maintenance.Fire;
        fire.State.ShouldBe(Completed, fire.ToString());
        _maintenance.Run = (await MaintenanceCalls.Until(
            () => MaintenanceCalls.Children(_state, _maintenance.Person, fire.Id, CancellationToken.None),
            runs => runs.Count > 0 && runs.All(run => run.HasEnded),
            CancellationToken.None).ConfigureAwait(false)).ShouldHaveSingleItem();
        _maintenance.Run.State.ShouldBe(Completed, _maintenance.Run.ToString());
        _maintenance.Run.TriggerSource.ShouldBe("Scheduled");
    }

    [Then("run history shows the steps {string} and {string} of the run, both Completed")]
    public async Task HistoryShowsTheSteps(string first, string second)
    {
        // A run holds a record for each stage, and a stage holds the records of its steps.
        var stage = (await EndedChildren(_maintenance.Run, 1).ConfigureAwait(false)).ShouldHaveSingleItem();
        (stage.Name, stage.State).ShouldBe((NoStage, Completed), stage.ToString());
        (await EndedChildren(stage, 2).ConfigureAwait(false)).Select(step => (step.Name, step.State))
            .ShouldBe([(first, Completed), (second, Completed)], ignoreOrder: true);
    }

    [Then("the maintenance table comes to hold {int} {string} rows and {int} {string} rows")]
    public async Task TableComesToHold(int first, string firstKind, int second, string secondKind)
    {
        await MaintenanceCalls.Until(
            () => MaintenanceCalls.Rows(_state, firstKind, CancellationToken.None), rows => rows == first, CancellationToken.None).ConfigureAwait(false);
        await TableHolds(first, firstKind, second, secondKind).ConfigureAwait(false);
    }

    [Then("the fire ends Failed with a reason that contains {string}")]
    public void FireEndsFailed(string reason)
    {
        _maintenance.Fire.State.ShouldBe("Failed", _maintenance.Fire.ToString());
        _maintenance.Fire.ResultMessage.ShouldNotBeNull().ShouldContain(reason, Case.Sensitive);
    }

    [Then("the fire started no run")]
    public async Task FireStartedNoRun() =>
        (await MaintenanceCalls.Children(_state, _maintenance.Person, _maintenance.Fire.Id, CancellationToken.None).ConfigureAwait(false)).ShouldBeEmpty();

    // Records are written in the background, so they can follow the end of the run.
    private Task<IReadOnlyList<ExecutionRecord>> EndedChildren(ExecutionRecord parent, int count) => MaintenanceCalls.Until(
        () => MaintenanceCalls.Children(_state, _maintenance.Person, parent.Id, CancellationToken.None),
        records => records.Count(record => record.HasEnded) >= count,
        CancellationToken.None);

    private Task<Guid> Organization() => MaintenanceCalls.OrganizationId(_state, _maintenance.Person, CancellationToken.None);

    private async Task MakePipeline(object body)
    {
        var made = await MaintenanceCalls.Send(_state, _maintenance.Person, HttpMethod.Post, "/pipelines/graph", body, CancellationToken.None).ConfigureAwait(false);
        made.Status.ShouldBeOneOf([200, 201], made.Body);
        _maintenance.PipelineId = await MaintenanceCalls.PipelineId(_state, _maintenance.Person, _maintenance.Pipeline, CancellationToken.None).ConfigureAwait(false);
    }

    // The scheduler looks for new schedules once a minute, so the fire comes within the time the run allows for a wait.
    private async Task MakeScheduleAndWait(string? store)
    {
        var body = MaintenanceBodies.Schedule(_maintenance.Schedule, _maintenance.Pipeline, _maintenance.PipelineId, _maintenance.Person, store);
        var made = await MaintenanceCalls.Send(_state, _maintenance.Person, HttpMethod.Post, "/schedules", body, CancellationToken.None).ConfigureAwait(false);
        _maintenance.ScheduleMade = made.Status is >= 200 and < 300;
        made.Status.ShouldBe(200, made.Body);

        var fire = await MaintenanceCalls.Until(
            () => MaintenanceCalls.Fire(_state, _maintenance.Person, _maintenance.Schedule, CancellationToken.None),
            record => record is { HasEnded: true },
            CancellationToken.None).ConfigureAwait(false);
        fire.ShouldNotBeNull($"The scheduler did not fire '{_maintenance.Schedule}' in the time the run allows for a wait.");
        fire.HasEnded.ShouldBeTrue(fire.ToString());
        _maintenance.Fire = fire;
    }
}
