using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Messages;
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
    private Result<IReadOnlyList<CommittedLoad>>? _loads;

    [Given("the tracker answers every run as an open run")]
    public void TheRunsAreOpen() => scenario.RunsAreOpen();

    [Given("the close of the run {string} is cancelled")]
    public void TheCloseIsCancelled(string run) => scenario.Tracker
        .Setup(t => t.Close(scenario.IdOf(run), It.IsAny<IExecutionStateType>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()))
        .ReturnsAsync((Result)Cancelled.From(new GenericMessage("the close was cancelled")));

    [Given("the run {string} has one record under it, {string}, that is {string}")]
    public void TheRunHasOneRecordUnderIt(string run, string record, string state)
        => scenario.RecordUnder(scenario.IdOf(run), scenario.IdOf(record), ExecutionStateTypes.ByName(state));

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
    public void TheStartAgainSucceeds() => Assert.True(scenario.StartedAgain.ShouldNotBeNull().IsSuccess, scenario.StartedAgain.ShouldNotBeNull().CurrentMessage);

    [Then("the start-again fails")]
    public void TheStartAgainFails() => Assert.True(scenario.StartedAgain.ShouldNotBeNull().IsFailure);

    [Then("the new run acts for the person {string}")]
    public void TheNewRunActsFor(string person) => Assert.Equal(Guid.Parse(person), NewRun().PersonId);

    [Then("the new run acts for no person")]
    public void TheNewRunActsForNoPerson() => Assert.Null(NewRun().PersonId);

    [Then("the new run continues the run {string}")]
    public void TheNewRunContinues(string run) => Assert.Equal(scenario.IdOf(run), NewRun().ContinuesRun);

    [Then("the new run is of the pipeline of the run {string}, in its tenant, with {string} {int}")]
    public void TheNewRunIsOf(string run, string parameter, int value)
    {
        var started = NewRun();
        started.PipelineId.ShouldBe(scenario.Run(run).PipelineId);
        started.TenantId.ShouldBe(RunRequestStoreScenario.Tenant);
        started.Parameters.ShouldNotBeNull()[parameter].ShouldBe(value);
    }

    [Then("the one request row inserted is of the new run with {int} restart(s)")]
    public void TheRequestRowIsOfTheNewRun(int restarts)
    {
        var stored = scenario.CallsOf<InsertCommand<EtlPipelineRunRequestRecord>>().ShouldHaveSingleItem().Data.ShouldHaveSingleItem();
        stored.ExecutionId.ShouldBe(NewRun().ExecutionId);
        stored.Restarts.ShouldBe(restarts);
    }

    [Then("the one execution row inserted is of the new run")]
    public void TheExecutionRowIsOfTheNewRun()
        => scenario.CallsOf<InsertCommand<EtlPipelineExecutionRecord>>().ShouldHaveSingleItem().Data.ShouldHaveSingleItem().Id.ShouldBe(NewRun().ExecutionId);

    [Then("the transaction started the new run, which continues the run {string}")]
    public void TheTransactionStartedTheNewRun(string run)
    {
        var start = scenario.Written.Where(write => write.Start is not null).ShouldHaveSingleItem().Start.ShouldNotBeNull();
        start.Id.ShouldBe(NewRun().ExecutionId);
        start.StartingState.ShouldBe(ExecutionStateTypes.Scheduled);
        start.Parameters.ShouldNotBeNull()["ContinuesRun"].ShouldBe(scenario.IdOf(run));
    }

    [Then("the transaction ended the run {string} as {string}, stating the new run")]
    public void TheTransactionEndedTheRun(string run, string state)
    {
        var end = scenario.Written.Where(write => write.Id == scenario.IdOf(run)).ShouldHaveSingleItem().End.ShouldNotBeNull();
        end.FinalState.Name.ShouldBe(state);
        end.ResultCode.ShouldBe("ServerStopped");
        end.ResultMessage.ShouldNotBeNull().ShouldContain(NewRun().ExecutionId.ToString());
    }

    [Then("the transaction ended the runs")]
    public void TheTransactionEndedTheRuns(DataTable runs)
        => scenario.Written.Where(write => write.End is not null).Select(write => (write.Id, write.End.ShouldNotBeNull().FinalState.Name))
            .ShouldBe(runs.Rows.Select(row => (scenario.IdOf(row["run"]), row["state"])));

    [Then("no execution item was written")]
    public void NoExecutionItemWasWritten() => scenario.Written.ShouldBeEmpty();

    [Then("the run request store made {int} write(s)")]
    public void TheStoreMadeWrites(int writes) => scenario.Calls.Count.ShouldBe(writes);

    [Then("the run {string} was closed once as {string} with the code {string} and the text {string}")]
    public void TheRunWasClosedWith(string run, string state, string code, string text)
        => scenario.Tracker.Verify(t => t.Close(scenario.IdOf(run), ExecutionStateTypes.ByName(state), code, text, It.IsAny<CancellationToken>()), Times.Once);

    [Then("the committed loads are")]
    public void TheCommittedLoadsAre(DataTable loads)
    {
        Assert.True(_loads.ShouldNotBeNull().IsSuccess, _loads.ShouldNotBeNull().CurrentMessage);
        Assert.Equal(
            loads.Rows.Select(row => new CommittedLoad(row["destination"], long.Parse(row["rows"], CultureInfo.InvariantCulture), bool.Parse(row["repeats"]))).ToList(),
            Assert.IsAssignableFrom<IReadOnlyList<CommittedLoad>>(_loads.ShouldNotBeNull().ShouldHaveSucceeded()).OrderBy(load => load.Destination, StringComparer.Ordinal).ToList());
    }

    [Then("the committed loads cannot be read")]
    public void TheCommittedLoadsCannotBeRead() => Assert.True(_loads.ShouldNotBeNull().IsFailure);

    private PipelineExecutionRequest NewRun()
    {
        Assert.True(scenario.StartedAgain.ShouldNotBeNull().IsSuccess, scenario.StartedAgain.ShouldNotBeNull().CurrentMessage);
        return scenario.StartedAgain.ShouldNotBeNull().ShouldHaveSucceeded();
    }
}
