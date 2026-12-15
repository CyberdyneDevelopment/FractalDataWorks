using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Moq;
using Reqnroll;
using Xunit;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of PipelineRunRequests.feature that start a cut-off run again, give up on one, and read what it committed (FDW-3216, FDW-4084). They
/// replace xUnit cases this project held for the store (FDW-9523).
/// </summary>
[Binding]
internal sealed class RunRestartSteps(RunRequestStoreScenario scenario)
{
    private IGenericResult<IReadOnlyList<CommittedLoad>>? _loads;

    [Given("the tracker opens a new run as {string}")]
    public void TheTrackerOpensANewRunAs(string id) => scenario.CreatedItemIs(Guid.Parse(id));

    [Given("the run {string} acts for the person {string} and continues the run {string}")]
    public void TheRunActsForAndContinues(string run, string person, string first)
        => scenario.RunIs(run, RunRequestStoreScenario.Request(run, "Size", 5, Guid.Parse(person), Guid.Parse(first)));

    [Given("the run {string} is running with one stage whose committed loads are")]
    public void TheRunIsRunningWithLoads(string run, DataTable loads)
        => scenario.StageWithEvents(scenario.IdOf(run), [.. loads.Rows.Select(row => new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["destination"] = row["destination"],
            ["rowsCommitted"] = long.Parse(row["rows"], CultureInfo.InvariantCulture),
            ["targetEmptied"] = bool.Parse(row["repeats"]),
            ["wholeSet"] = false,
            ["repeatsToSameResult"] = bool.Parse(row["repeats"]),
        })]);

    [When("the run {string} is started again after {int} restart(s)")]
    public async Task TheRunIsStartedAgain(string run, int restarts)
        => scenario.StartedAgain = await scenario.Store.StartAgain(new InterruptedRun(scenario.Run(run), restarts), TestContext.Current.CancellationToken);

    [When("a run of no tenant is started again after {int} restart(s)")]
    public Task ARunOfNoTenantIsStartedAgain(int restarts) => TheRunIsStartedAgain(RunRequestStoreScenario.NoTenantRun, restarts);

    [When("the run request store gives up on the run {string} after {int} restart(s) because {string}")]
    public async Task TheStoreGivesUp(string run, int restarts, string reason)
        => scenario.Answers[run] = await scenario.Store.GiveUp(new InterruptedRun(scenario.Run(run), restarts), reason, TestContext.Current.CancellationToken);

    [When("the committed loads of the run {string} are read")]
    public async Task TheCommittedLoadsAreRead(string run)
        => _loads = await scenario.Store.CommittedLoads(new InterruptedRun(scenario.Run(run), 0), TestContext.Current.CancellationToken);

    [Then("the start-again succeeds")]
    public void TheStartAgainSucceeds() => Assert.True(scenario.StartedAgain!.IsSuccess, scenario.StartedAgain.CurrentMessage);

    [Then("the start-again fails")]
    public void TheStartAgainFails() => Assert.True(scenario.StartedAgain!.IsFailure);

    [Then("the new run acts for the person {string}")]
    public void TheNewRunActsFor(string person) => Assert.Equal(Guid.Parse(person), NewRun().PersonId);

    [Then("the new run acts for no person")]
    public void TheNewRunActsForNoPerson() => Assert.Null(NewRun().PersonId);

    [Then("the new run continues the run {string}")]
    public void TheNewRunContinues(string run) => Assert.Equal(scenario.IdOf(run), NewRun().ContinuesRun);

    [Then("the new run is {string}, of the pipeline of the run {string}, in its tenant, with {string} {int}")]
    public void TheNewRunIs(string id, string run, string parameter, int value)
    {
        var started = NewRun();
        Assert.Equal(Guid.Parse(id), started.ExecutionId);
        Assert.Equal(scenario.Run(run).PipelineId, started.PipelineId);
        Assert.Equal(RunRequestStoreScenario.Tenant, started.TenantId);
        Assert.Equal<object?>(value, Assert.IsAssignableFrom<IReadOnlyDictionary<string, object?>>(started.Parameters)[parameter]);
    }

    [Then("the one request row inserted is of the run {string} with {int} restart(s)")]
    public void TheRequestRowIs(string id, int restarts)
    {
        var stored = Assert.Single(Assert.Single(scenario.CallsOf<InsertCommand<EtlPipelineRunRequestRecord>>()).Data);
        Assert.Equal(Guid.Parse(id), stored.ExecutionId);
        Assert.Equal(restarts, stored.Restarts);
    }

    [Then("the one execution row inserted is of the run {string}")]
    public void TheExecutionRowIs(string id)
        => Assert.Equal(Guid.Parse(id), Assert.Single(Assert.Single(scenario.CallsOf<InsertCommand<EtlPipelineExecutionRecord>>()).Data).Id);

    [Then("the run {string} was closed once as {string} with the code {string}, stating the run {string}")]
    public void TheRunWasClosedStating(string run, string state, string code, string other)
        => scenario.Tracker.Verify(
            t => t.Close(
                scenario.IdOf(run), ExecutionStateTypes.ByName(state), code, It.Is<string?>(message => message!.Contains(other, StringComparison.Ordinal)),
                It.IsAny<CancellationToken>()),
            Times.Once);

    [Then("the run {string} was closed once as {string} with the code {string} and the text {string}")]
    public void TheRunWasClosedWith(string run, string state, string code, string text)
        => scenario.Tracker.Verify(t => t.Close(scenario.IdOf(run), ExecutionStateTypes.ByName(state), code, text, It.IsAny<CancellationToken>()), Times.Once);

    [Then("the tracker opened one run that continues the run {string}")]
    public void TheTrackerOpenedOneRunThatContinues(string run)
        => scenario.Tracker.Verify(
            t => t.CreateItem(
                It.IsAny<IExecutionItemType>(), It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<Guid?>(), It.IsAny<DateTimeOffset?>(), It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.Is<IReadOnlyDictionary<string, object?>?>(parameters => parameters != null && Equals(parameters["ContinuesRun"], scenario.IdOf(run))),
                It.IsAny<CancellationToken>()),
            Times.Once);

    [Then("the tracker opened no run")]
    public void TheTrackerOpenedNoRun()
        => scenario.Tracker.Verify(
            t => t.CreateItem(
                It.IsAny<IExecutionItemType>(), It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<Guid?>(), It.IsAny<DateTimeOffset?>(), It.IsAny<Guid?>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<CancellationToken>()),
            Times.Never);

    [Then("the run {string} was neither completed nor closed")]
    public void TheRunWasNeitherCompletedNorClosed(string run)
    {
        scenario.Tracker.Verify(t => t.Complete(scenario.IdOf(run), It.IsAny<bool>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
        scenario.Tracker.Verify(
            t => t.Close(scenario.IdOf(run), It.IsAny<IExecutionStateType>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Then("the committed loads are")]
    public void TheCommittedLoadsAre(DataTable loads)
    {
        Assert.True(_loads!.IsSuccess, _loads.CurrentMessage);
        Assert.Equal(
            loads.Rows.Select(row => new CommittedLoad(row["destination"], long.Parse(row["rows"], CultureInfo.InvariantCulture), bool.Parse(row["repeats"]))).ToList(),
            Assert.IsAssignableFrom<IReadOnlyList<CommittedLoad>>(_loads.Value).OrderBy(load => load.Destination, StringComparer.Ordinal).ToList());
    }

    [Then("the committed loads cannot be read")]
    public void TheCommittedLoadsCannotBeRead() => Assert.True(_loads!.IsFailure);

    private PipelineExecutionRequest NewRun()
    {
        Assert.True(scenario.StartedAgain!.IsSuccess, scenario.StartedAgain.CurrentMessage);
        return scenario.StartedAgain.Value!;
    }
}
