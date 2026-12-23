using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Results;
using Fdw.Services.Buffering;
using Microsoft.Extensions.Logging;
using Moq;
using Reqnroll;
using Xunit;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of ExecutionFlowReports.feature that open a step's stage, finish it, end the run (the drain of its writer) and read what the writer and the
/// reporter logged (FDW-1602, FDW-3784, FDW-9639). They replace xUnit cases this project held for the reporter (FDW-9523). Each step that asserts what was
/// written first awaits the writer's seam for it.
/// </summary>
[Binding]
internal sealed class FlowStageSteps(FlowReportScenario scenario)
{
    private static readonly Dictionary<string, int> LogLines = new(StringComparer.Ordinal)
    {
        ["ReportNotWritten"] = 20967,
        ["ReportUnderUnwritten"] = 71011,
        ["CallRefused"] = 89639,
        ["CallAfterEnd"] = 99639,
        ["DrainGaveUp"] = 119639,
    };

    private CancellationTokenSource? _run;
    private int _unwritten;

    [Given("the tracker cannot open a stage: {string}")]
    public void TheTrackerCannotOpenAStage(string reason)
    {
        scenario.Tracker
            .Setup(t => t.CreateItem(It.IsAny<ExecutionItemStart>(), It.IsAny<HeldExecutionItem?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<HeldExecutionItem>.Failure(new GenericMessage(reason)));

        // Why the write of several records too: the tracker refuses a batch whole when one of its starts is refused.
        scenario.Tracker
            .Setup(t => t.Write(It.IsAny<IReadOnlyList<ExecutionItemWrite>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(GenericResult<IReadOnlyList<HeldExecutionItem>>.Failure(new GenericMessage(reason)));
    }

    [Given("the stage has started")]
    public Task TheStageHasStarted() => scenario.StageRecord();

    [Given("a full queue refuses a report")]
    public void AFullQueueRefuses() => scenario.FullQueueRule = FullQueueRules.Refuse;

    [When("the step {string} starts at the top of the run")]
    public async Task TheStepStartsAtTheTop(string step) => scenario.StepStage = await scenario.Start(step, null);

    [When("the step {string} starts inside the stage")]
    public async Task TheStepStartsInsideTheStage(string step) => scenario.StepStage = await scenario.Start(step, await scenario.StageRecord());

    [When("the step {string} starts inside the last step")]
    public async Task TheStepStartsInsideTheLastStep(string step) => scenario.StepStage = await scenario.Start(step, Assert.IsType<Guid>(scenario.StepStage));

    [When("the step {string} starts inside a step that never started")]
    public async Task TheStepStartsInsideAnUnknownStep(string step) => scenario.StepStage = await scenario.Start(step, FlowReportScenario.Unknown);

    [When("the step {string} succeeds")]
    public Task TheNamedStepSucceeds(string step)
        => scenario.Reporter.StepFinished(scenario.Named[step], GenericResult.Success(), FlowReportScenario.FlowStart, TestContext.Current.CancellationToken);

    [Then("the tracker wrote together, in one write, {int} records")]
    public async Task TheTrackerWroteTogether(int records)
    {
        await scenario.Settled();
        Assert.Equal([records], scenario.Together);
    }

    [Then("the tracker opened one stage {string} in the tenant, under the step {string}")]
    public Task TheTrackerOpenedAStageUnderTheStep(string step, string parent) => OpenedUnder(step, () => scenario.Named[parent]);

    [Then("the step {string} was completed once as succeeded")]
    public async Task TheNamedStepWasCompleted(string step)
    {
        await scenario.Settled();
        Assert.Single(scenario.Closed, closed => closed.ItemId == scenario.Named[step] && ReferenceEquals(closed.State, ExecutionStateTypes.Completed));
    }

    [Then("the tracker opened and closed no stage one write at a time after the stage started")]
    public async Task NoStageOneAtATime()
    {
        await scenario.Settled();
        scenario.Tracker.Verify(t => t.CreateItem(It.IsAny<ExecutionItemStart>(), It.IsAny<HeldExecutionItem?>(), It.IsAny<CancellationToken>()), Times.Once);
        scenario.Tracker.Verify(
            t => t.Close(It.IsAny<HeldExecutionItem>(), It.IsAny<IExecutionStateType>(), It.IsAny<DateTimeOffset>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [When("a step that never started finishes")]
    public Task AStepThatNeverStartedFinishes()
        => scenario.Reporter.StepFinished(FlowReportScenario.Unknown, GenericResult.Success(), FlowReportScenario.FlowStart, TestContext.Current.CancellationToken);

    [When("the stage's step succeeds")]
    public async Task TheStepSucceeds()
        => await scenario.Reporter.StepFinished(await scenario.StageRecord(), GenericResult.Success(), FlowReportScenario.FlowStart, TestContext.Current.CancellationToken);

    [When("the stage's step succeeds, having ended at {string}")]
    public async Task TheStepSucceedsAt(string endedAt)
        => await scenario.Reporter.StepFinished(await scenario.StageRecord(), GenericResult.Success(), Moment(endedAt), TestContext.Current.CancellationToken);

    [When("the stage's step fails: {string}")]
    public async Task TheStepFails(string reason)
        => await scenario.Reporter.StepFinished(
            await scenario.StageRecord(), GenericResult.Failure(new GenericMessage(reason)), FlowReportScenario.FlowStart, TestContext.Current.CancellationToken);

    [When("the stage's step is cancelled")]
    public async Task TheStepIsCancelled() => await scenario.Reporter.StepCancelled(await scenario.StageRecord(), FlowReportScenario.FlowStart, TestContext.Current.CancellationToken);

    [When("the stage's step is cancelled, having ended at {string}")]
    public async Task TheStepIsCancelledAt(string endedAt)
        => await scenario.Reporter.StepCancelled(await scenario.StageRecord(), Moment(endedAt), TestContext.Current.CancellationToken);

    [When("the run is cancelled and the stage's step is cancelled with the run's token")]
    public async Task TheRunIsCancelled()
    {
        _run = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        await _run.CancelAsync();
        await scenario.Reporter.StepCancelled(await scenario.StageRecord(), FlowReportScenario.FlowStart, _run.Token);
    }

    [Given("the run's records wait at most {int} milliseconds to be written at its end")]
    public void TheDrainLimitIs(int milliseconds) => scenario.DrainLimit = TimeSpan.FromMilliseconds(milliseconds);

    [When("the run ends")]
    public async Task TheRunEnds() => _unwritten = await scenario.Writer.Drain(TestContext.Current.CancellationToken);

    [Then("the tracker was asked to open the step's stage with the id the run made for it")]
    public async Task TheTrackerWasAskedWithTheRunsId()
    {
        await scenario.Settled();

        // Why version 7: the run makes the id before the stage is written, and the tracker keeps it as the stage's Id (FDW-9639).
        var record = Assert.IsType<Guid>(scenario.StepStage);
        Assert.Equal(7, record.Version);
        scenario.Tracker.Verify(t => t.CreateItem(It.Is<ExecutionItemStart>(start => start.Id == record), It.IsAny<HeldExecutionItem?>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Then("the end of the run found {int} record(s) not written")]
    public void TheEndOfTheRunFound(int count) => Assert.Equal(count, _unwritten);

    [Then("the tracker opened one stage {string} in the tenant, under the run")]
    public Task TheTrackerOpenedAStageUnderTheRun(string step) => OpenedUnder(step, () => FlowReportScenario.Run);

    [Then("the tracker opened one stage {string} in the tenant, under the stage")]
    public Task TheTrackerOpenedAStageUnderTheStage(string step) => OpenedUnder(step, () => Assert.IsType<Guid>(scenario.Stage));

    [Then("the tracker opened no stage {string}")]
    public async Task TheTrackerOpenedNoStageNamed(string step)
    {
        await scenario.Settled();
        Assert.DoesNotContain(scenario.Opened, opened => string.Equals(opened.Start.Name, step, StringComparison.Ordinal));
    }

    [Then("the tracker opened no stage")]
    public async Task TheTrackerOpenedNoStage()
    {
        await scenario.Settled();
        Assert.Empty(scenario.Opened);
    }

    [Then("the stage went Running once")]
    public async Task TheStageWentRunning()
    {
        await scenario.Settled();

        // Why at its creation: the stage is created Running in one write, and no later move is made (FDW-9639).
        var record = Assert.IsType<Guid>(scenario.StepStage);
        Assert.Single(scenario.Opened, opened => opened.Start.Id == record && ReferenceEquals(opened.Start.StartingState, ExecutionStateTypes.Running));
        scenario.Tracker.Verify(
            t => t.TransitionState(It.IsAny<HeldExecutionItem>(), It.IsAny<IExecutionStateType>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
        scenario.Tracker.Verify(
            t => t.TransitionState(It.IsAny<Guid>(), It.IsAny<IExecutionStateType>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Then("the stage was completed once as succeeded with the code {string}")]
    public async Task TheStageWasCompletedAsSucceeded(string code)
    {
        await scenario.Settled();
        Assert.Single(scenario.Closed, closed => IsTheStage(closed) && ReferenceEquals(closed.State, ExecutionStateTypes.Completed) && Is(closed.Code, code));
    }

    [Then("the stage was completed once as failed with the code {string} and the text {string}")]
    public async Task TheStageWasCompletedAsFailed(string code, string text)
    {
        await scenario.Settled();
        Assert.Single(
            scenario.Closed, closed => IsTheStage(closed) && ReferenceEquals(closed.State, ExecutionStateTypes.Failed) && Is(closed.Code, code) && Is(closed.Message, text));
    }

    [Then("the stage was closed once as {string} with the code {string}")]
    public async Task TheStageWasClosed(string state, string code)
    {
        await scenario.Settled();
        Assert.Single(scenario.Closed, closed => IsTheStage(closed) && ReferenceEquals(closed.State, ExecutionStateTypes.ByName(state)) && Is(closed.Code, code));
    }

    [Then("the stage was closed once, with the end time {string}")]
    public async Task TheStageWasClosedWithTheEndTime(string completedAt)
    {
        await scenario.Settled();
        Assert.Equal(Moment(completedAt), Assert.Single(scenario.Closed, IsTheStage).CompletedAt);
    }

    [Then("the stage was never completed as failed with the code {string}")]
    public async Task TheStageWasNeverCompletedAsFailed(string code)
    {
        await scenario.Settled();
        Assert.DoesNotContain(scenario.Closed, closed => IsTheStage(closed) && ReferenceEquals(closed.State, ExecutionStateTypes.Failed) && Is(closed.Code, code));
    }

    [Then("the tracker completed no stage")]
    public async Task TheTrackerCompletedNoStage()
    {
        await scenario.Settled();
        Assert.Empty(scenario.Closed);
    }

    [Then("the writer logged {string} once, at {word}")]
    public Task TheWriterLoggedOnce(string line, string level) => Logged(line, 1, level);

    [Then("the reporter logged {string} once, at {word}")]
    public Task TheReporterLoggedOnce(string line, string level) => Logged(line, 1, level);

    [Then("the reporter logged {string} {int} times, at {word}")]
    public Task TheReporterLogged(string line, int count, string level) => Logged(line, count, level);

    [Then("the writer logged that {int} records were not written")]
    public void TheWriterLoggedTheUnwritten(int count)
        => Assert.StartsWith($"{count} call(s) of IFlowReporter were not written", Assert.Single(scenario.Log.Of(LogLines["DrainGaveUp"])).Text, StringComparison.Ordinal);

    [Then("the reporter logged no warning or error")]
    public async Task TheReporterLoggedNoWarning()
    {
        await scenario.Settled();
        Assert.DoesNotContain(scenario.Log.Lines, line => line.Level >= LogLevel.Warning);
    }

    private async Task Logged(string line, int count, string level)
    {
        await scenario.Settled();
        var lines = scenario.Log.Of(LogLines[line]);
        Assert.Equal(count, lines.Count);
        Assert.All(lines, logged => Assert.Equal(Enum.Parse<LogLevel>(level), logged.Level));
    }

    private static bool Is(string? stated, string expected) => string.Equals(stated, expected, StringComparison.Ordinal);

    private static DateTimeOffset Moment(string text) => DateTimeOffset.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

    private bool IsTheStage(ClosedFlowStage closed) => scenario.Stage is { } stage && closed.ItemId == stage;

    // Why the parent is read after the run's records are settled: the stage's record is only known once it has started.
    private async Task OpenedUnder(string step, Func<Guid> parent)
    {
        await scenario.Settled();
        var under = parent();
        Assert.Single(
            scenario.Opened,
            opened => Is(opened.Start.Name, step) && ReferenceEquals(opened.Start.ItemType, ExecutionItemTypes.Stage) && opened.Start.TenantId == FlowReportScenario.Tenant
                && opened.Start.SubjectId is null && opened.Start.DueAt is null && opened.Parent?.Item.Id == under);
    }
}
