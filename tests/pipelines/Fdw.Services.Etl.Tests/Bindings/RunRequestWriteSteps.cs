using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Hosts.Abstractions;
using Fdw.Services.Pipelines;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Reqnroll;
using Xunit;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of PipelineRunRequests.feature that set up the store's host and writes, and that record, hold and forget a run's request (FDW-3216,
/// FDW-4084). They replace xUnit cases this project held for the store (FDW-9523).
/// </summary>
[Binding]
internal sealed class RunRequestWriteSteps(RunRequestStoreScenario scenario)
{
    [Given("the run request store's host {string} keeps its runs in the operational store {string}")]
    public void TheHostKeepsItsRunsIn(string host, string store)
    {
        scenario.PipelineRuns.OperationalConnection = store;
        scenario.BuildFor(host);
    }

    [When("the run request store's host states no operational store")]
    public void TheHostStatesNoOperationalStore() => scenario.PipelineRuns.OperationalConnection = null;

    // Each row is one write's answer, in turn: a failure with its text, or the rows it changed.
    [Given("the run request store's writes answer in turn")]
    public void TheWritesAnswerInTurn(DataTable answers)
        => scenario.WritesReturn([.. answers.Rows.Select(row => string.IsNullOrEmpty(row["failure"])
            ? Result<int>.Succeeded(int.Parse(row["rows"], CultureInfo.InvariantCulture))
            : Failure.From(new GenericMessage(row["failure"])))]);

    [Given("every write of the run request store succeeds")]
    public void EveryWriteSucceeds() => scenario.WritesReturn();

    [Given("the Host row of this host cannot be read: {string}")]
    public void TheHostRowCannotBeRead(string reason)
        => scenario.Hosts.Setup(h => h.Get(scenario.HostName, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Failure.From(new GenericMessage(reason)));

    [Given("the Host row of this host has the id {string}")]
    public void TheHostRowHasTheId(string id) => scenario.HostRowIs(Guid.Parse(id));

    [When("the run {string} is recorded")]
    public async Task TheRunIsRecorded(string run) => scenario.Answers[run] = await scenario.Store.Record(scenario.Run(run), TestContext.Current.CancellationToken);

    [When("a run of no tenant is recorded")]
    public Task ARunOfNoTenantIsRecorded() => TheRunIsRecorded(RunRequestStoreScenario.NoTenantRun);

    [When("the run {string}, whose parameter {string} holds a value that cannot be kept, is recorded")]
    public Task TheRunWithAValueThatCannotBeKeptIsRecorded(string run, string parameter)
    {
        scenario.RunIs(run, RunRequestStoreScenario.Request(run, parameter, new object()));
        return TheRunIsRecorded(run);
    }

    [When("the run {string}, held until {string}, is recorded")]
    public Task TheRunHeldUntilIsRecorded(string run, string due)
    {
        scenario.RunIs(run, new PipelineExecutionRequest
        {
            ExecutionId = Guid.NewGuid(),
            PipelineId = Guid.NewGuid(),
            PipelineName = run,
            TriggerSource = "Api",
            TenantId = RunRequestStoreScenario.Tenant,
            RunRoles = ["DataWriter"],
            HeldUntil = DateTimeOffset.Parse(due, CultureInfo.InvariantCulture)
        });
        return TheRunIsRecorded(run);
    }

    [When("the run {string} is held until {string}")]
    public async Task TheRunIsHeldUntil(string run, string due)
        => scenario.Answers[run] = await scenario.Store.RecordHeld(
            scenario.Run(run), DateTimeOffset.Parse(due, CultureInfo.InvariantCulture), TestContext.Current.CancellationToken);

    [When("the run {string} is forgotten")]
    public async Task TheRunIsForgotten(string run) => scenario.Answers[run] = await scenario.Store.Forget(scenario.IdOf(run), TestContext.Current.CancellationToken);

    [Then("the run request store's answer for {string} is a success")]
    public void TheAnswerIsASuccess(string run) => Assert.True(scenario.Answers[run].IsSuccess, scenario.Answers[run].CurrentMessage);

    [Then("the run request store's answer for {string} is a failure")]
    public void TheAnswerIsAFailure(string run) => Assert.True(scenario.Answers[run].IsFailure);

    [Then("the run request store's answer for {string} is a cancel")]
    public void TheAnswerIsACancel(string run) => Assert.True(scenario.Answers[run].IsCancelled, scenario.Answers[run].CurrentMessage);

    [Then("the run request store's answer for {string} is a failure stating {string}")]
    public void TheAnswerIsAFailureStating(string run, string text)
    {
        Assert.True(scenario.Answers[run].IsFailure);
        Assert.Contains(text, Assert.IsType<string>(scenario.Answers[run].CurrentMessage), StringComparison.Ordinal);
    }

    [Then("the run request store's answer for {string} is a failure stating the run and {string}")]
    public void TheAnswerIsAFailureStatingTheRunAnd(string run, string text)
    {
        TheAnswerIsAFailureStating(run, scenario.IdOf(run).ToString());
        TheAnswerIsAFailureStating(run, text);
    }

    [Then("the run request store made no call")]
    public void MadeNoCall() => Assert.Empty(scenario.Calls);

    [Then("the run request store made one call, an insert into {string} {string} {string}")]
    public void MadeOneInsert(string connection, string schema, string table)
    {
        var (command, target) = Assert.Single(scenario.Calls);
        Assert.Equal(new DataStoreTarget(connection, schema, table), target);
        Assert.IsType<InsertCommand<EtlPipelineRunRequestRecord>>(command);
    }

    [Then("the row inserted is of the run {string} in its tenant, held until no time, its request reading back as {string} with {string} {int}")]
    public void TheRowInsertedIsOf(string run, string pipeline, string parameter, int value)
    {
        var id = scenario.IdOf(run);
        var row = Assert.Single(Assert.IsType<InsertCommand<EtlPipelineRunRequestRecord>>(Assert.Single(scenario.Calls).Command).Data);
        Assert.Equal(id, row.ExecutionId);
        Assert.Equal(RunRequestStoreScenario.Tenant, row.TenantId);
        Assert.Null(row.HeldUntil);
        var back = PipelineRunRequestJson.Read(id, row.Request, null, NullLogger<PipelineRunRequestStore>.Instance).ShouldHaveSucceeded();
        Assert.Equal(pipeline, back.PipelineName);
        Assert.Equal<object?>(value, Assert.IsAssignableFrom<IReadOnlyDictionary<string, object?>>(back.Parameters)[parameter]);
    }

    [Then("the row inserted is of the run {string}, held until {string}")]
    public void TheRowInsertedIsHeldUntil(string run, string due)
    {
        var row = Assert.Single(Assert.IsType<InsertCommand<EtlPipelineRunRequestRecord>>(Assert.Single(scenario.Calls).Command).Data);
        Assert.Equal(scenario.IdOf(run), row.ExecutionId);
        Assert.Equal(DateTimeOffset.Parse(due, CultureInfo.InvariantCulture), row.HeldUntil);
    }

    [Then("the second call rewrites a request holding {string} in the row of the run {string} only")]
    public void TheSecondCallRewrites(string text, string run)
    {
        var update = Assert.IsType<UpdateCommand<EtlPipelineRunRequestText>>(scenario.Calls[1].Command);
        Assert.Contains(text, update.Data.Request, StringComparison.Ordinal);
        RunRequestStoreScenario.OnlyCondition(update.Filter, "ExecutionId", scenario.IdOf(run));
    }

    [Then("the first call writes the hold {string} to the row of the run {string} only")]
    public void TheFirstCallWritesTheHold(string due, string run)
    {
        var update = Assert.IsType<UpdateCommand<EtlPipelineRunRequestHold>>(scenario.Calls[0].Command);
        Assert.Equal(DateTimeOffset.Parse(due, CultureInfo.InvariantCulture), update.Data.HeldUntil);
        RunRequestStoreScenario.OnlyCondition(update.Filter, "ExecutionId", scenario.IdOf(run));
    }

    [Then("the run request store made one call, a delete from {string} {string} {string} of the row of the run {string} only")]
    public void MadeOneDelete(string connection, string schema, string table, string run)
    {
        var (command, target) = Assert.Single(scenario.Calls);
        Assert.Equal(new DataStoreTarget(connection, schema, table), target);
        RunRequestStoreScenario.OnlyCondition(Assert.IsType<DeleteCommand>(command).Filter, "ExecutionId", scenario.IdOf(run));
    }

    [Then("the one request row inserted states this host")]
    public void TheRequestRowStatesThisHost()
        => Assert.Equal(RunRequestStoreScenario.ThisHost, Assert.Single(Assert.Single(scenario.CallsOf<InsertCommand<EtlPipelineRunRequestRecord>>()).Data).HostId);

    [Then("the one request row inserted states the person {string}")]
    public void TheRequestRowStatesThePerson(string person) => Assert.Equal(Guid.Parse(person), InsertedRow().PersonId);

    [Then("the one request row inserted states no person")]
    public void TheRequestRowStatesNoPerson() => Assert.Null(InsertedRow().PersonId);

    [Then("the Host row of this host was read once")]
    public void TheHostRowWasReadOnce() => scenario.Hosts.Verify(h => h.Get(scenario.HostName, It.IsAny<CancellationToken>()), Times.Once);

    [Then("no request row was inserted")]
    public void NoRequestRowWasInserted() => Assert.Empty(scenario.CallsOf<InsertCommand<EtlPipelineRunRequestRecord>>());

    [Then("the run request store deleted nothing")]
    public void DeletedNothing() => Assert.Empty(scenario.CallsOf<DeleteCommand>());

    [Then("the run request store deleted one row")]
    public void DeletedOneRow() => Assert.Single(scenario.CallsOf<DeleteCommand>());

    [Then("the run request store deleted the row of the run {string} only")]
    public void DeletedTheRowOf(string run)
        => RunRequestStoreScenario.OnlyCondition(Assert.Single(scenario.CallsOf<DeleteCommand>()).Filter, "ExecutionId", scenario.IdOf(run));

    private EtlPipelineRunRequestRecord InsertedRow() => Assert.Single(Assert.Single(scenario.CallsOf<InsertCommand<EtlPipelineRunRequestRecord>>()).Data);
}
