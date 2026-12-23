using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data.Abstractions;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Execution;
using Microsoft.Extensions.Logging;
using Moq;
using Reqnroll;
using Xunit;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of PipelineRunRequests.feature that set up the stored requests and run records a restart reads, and check how the store's recovery sorts
/// them (FDW-3216, FDW-4084). They replace xUnit cases this project held for the store (FDW-9523).
/// </summary>
[Binding]
internal sealed class RunRecoverySteps(RunRequestStoreScenario scenario)
{
    [Given("the stored rows of this host are of the runs")]
    public void TheStoredRowsAre(DataTable rows)
        => scenario.RowsAre([.. rows.Rows.Select(row => RunRequestStoreScenario.Row(
            scenario.Run(row["run"]),
            string.IsNullOrEmpty(row["held until"]) ? null : DateTimeOffset.Parse(row["held until"], CultureInfo.InvariantCulture),
            int.Parse(row["restarts"], CultureInfo.InvariantCulture)))]);

    // A row as one written before requests named their host: no host, and a request text that is not one.
    [Given("the stored row of the run {string} holds the request text {string}")]
    public void TheStoredRowHoldsTheText(string run, string text)
        => scenario.RowsAre([new EtlPipelineRunRequestRecord { ExecutionId = scenario.IdOf(run), TenantId = RunRequestStoreScenario.Tenant, Request = text }]);

    [Given("the record of the run {string} is {string}, made {int} minutes ago")]
    public void TheRecordOfTheRunIs(string run, string state, int minutes) => scenario.ItemIs(scenario.IdOf(run), ExecutionStateTypes.ByName(state), minutes);

    [Given("the run {string} was started by the run {string}")]
    public void TheRunWasStartedBy(string run, string parent) => scenario.ParentIs(scenario.IdOf(run), scenario.IdOf(parent));

    [Given("the record of the run {string} cannot be read: {string}")]
    public void TheRecordCannotBeRead(string run, string reason)
        => scenario.Tracker.Setup(t => t.GetItem(scenario.IdOf(run), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IExecutionItem>.Failure(new GenericMessage(reason)));

    [Given("no unstarted record is without a stored request")]
    public void NoUnstartedRecordIsWithoutARequest() => scenario.NoUnstartedRecordsWithoutRow();

    [Given("the unstarted records listed are of the runs {string}")]
    public void TheUnstartedRecordsListedAre(string runs) => scenario.Listed(ExecutionStateTypes.Scheduled, [.. Names(runs).Select(scenario.IdOf)]);

    [Given("no run is listed as waiting for approval")]
    public void NoRunIsListedAsWaitingForApproval() => scenario.Listed(ExecutionStateTypes.AwaitingApproval, []);

    [Given("another host holds the run {string}")]
    public void AnotherHostHolds(string run) => scenario.OtherHostHolds(scenario.IdOf(run), RunRequestStoreScenario.OtherHost);

    [Given("a stored request of the run {string} states no host")]
    public void AStoredRequestStatesNoHost(string run) => scenario.OtherHostHolds(scenario.IdOf(run), null);

    [Given("the keys of the stored requests read as none")]
    public void TheKeysReadAsNone()
        => scenario.Gateway.Setup(g => g.Execute<IEnumerable<EtlPipelineRunRequestKey>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<EtlPipelineRunRequestKey>>.Success([]));

    [Given("the keys of the stored requests cannot be read: {string}")]
    public void TheKeysCannotBeRead(string reason)
        => scenario.Gateway.Setup(g => g.Execute<IEnumerable<EtlPipelineRunRequestKey>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<EtlPipelineRunRequestKey>>.Failure(new GenericMessage(reason)));

    [Given("the stored requests cannot be read: {string}")]
    public void TheStoredRequestsCannotBeRead(string reason)
        => scenario.Gateway.Setup(g => g.Execute<IEnumerable<EtlPipelineRunRequestRecord>>(It.IsAny<IDataCommand>(), It.IsAny<DataStoreTarget>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IEnumerable<EtlPipelineRunRequestRecord>>.Failure(new GenericMessage(reason)));

    [Given("the tracker completes the run {string} as failed with the code {string}")]
    public void TheTrackerCompletesTheRun(string run, string code)
        => scenario.Tracker.Setup(t => t.Complete(scenario.IdOf(run), false, code, It.IsAny<string?>(), It.IsAny<CancellationToken>())).ReturnsAsync(GenericResult.Success());

    [When("the run request store recovers")]
    public async Task TheStoreRecovers() => scenario.Recovery = await scenario.Store.Recover(TestContext.Current.CancellationToken);

    [Then("the recovery succeeds")]
    public void TheRecoverySucceeds() => Assert.True(scenario.Recovery!.IsSuccess, scenario.Recovery.CurrentMessage);

    [Then("the recovery fails")]
    public void TheRecoveryFails() => Assert.True(scenario.Recovery!.IsFailure);

    [Then("the recovered waiting runs are {string}")]
    public void TheWaitingRunsAre(string runs) => Assert.Equal(Names(runs), Recovered().Requests.Select(request => request.PipelineName));

    [Then("the recovered approvals are {string}")]
    public void TheApprovalsAre(string runs) => Assert.Equal(Names(runs), Recovered().Approvals.Select(request => request.PipelineName));

    [Then("the recovered interrupted runs are {string}")]
    public void TheInterruptedRunsAre(string runs) => Assert.Equal(Names(runs), Recovered().Interrupted.Select(run => run.Request.PipelineName));

    [Then("the recovered run {string} is held until {string}")]
    public void TheRecoveredRunIsHeldUntil(string run, string due)
        => Assert.Equal(DateTimeOffset.Parse(due, CultureInfo.InvariantCulture), WaitingRun(run).HeldUntil);

    [Then("the recovered run {string} is held until no time")]
    public void TheRecoveredRunIsNotHeld(string run) => Assert.Null(WaitingRun(run).HeldUntil);

    [Then("the recovered interrupted run {string} had {int} restart(s)")]
    public void TheInterruptedRunHadRestarts(string run, int restarts)
        => Assert.Equal(restarts, Assert.Single(Recovered().Interrupted, interrupted => string.Equals(interrupted.Request.PipelineName, run, StringComparison.Ordinal)).Restarts);

    [Then("the recovery counts {int} unstarted record(s) without a request")]
    public void TheRecoveryCounts(int count) => Assert.Equal(count, Recovered().WithoutRequest);

    [Then("the run {string} was completed once as failed with the code {string}")]
    public void TheRunWasCompletedAsFailed(string run, string code)
        => scenario.Tracker.Verify(t => t.Complete(scenario.IdOf(run), false, code, It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);

    [Then("the record of the run {string} was never read")]
    public void TheRecordWasNeverRead(string run) => scenario.Tracker.Verify(t => t.GetItem(scenario.IdOf(run), It.IsAny<CancellationToken>()), Times.Never);

    [Then("the one read of stored requests filters on {string} equal to this host only")]
    public void TheReadFiltersOnThisHost(string property)
        => RunRequestStoreScenario.OnlyCondition(
            Assert.Single(scenario.CallsOf<Fdw.Commands.Data.QueryCommand<EtlPipelineRunRequestRecord>>()).Filter, property, RunRequestStoreScenario.ThisHost);

    [Then("the run request store logged the error {int} once")]
    public void TheStoreLoggedTheError(int eventId)
        => scenario.Logger.Verify(
            l => l.Log(LogLevel.Error, It.Is<EventId>(id => id.Id == eventId), It.IsAny<It.IsAnyType>(), null, It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);

    // The run names a step lists, comma-separated; none for an empty list.
    private static IReadOnlyList<string> Names(string runs)
        => [.. runs.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    private PipelineRunRecovery Recovered()
    {
        Assert.True(scenario.Recovery!.IsSuccess, scenario.Recovery.CurrentMessage);
        return scenario.Recovery.Value!;
    }

    private Fdw.Services.Etl.Abstractions.Execution.PipelineExecutionRequest WaitingRun(string run)
        => Assert.Single(Recovered().Requests, request => string.Equals(request.PipelineName, run, StringComparison.Ordinal));
}
