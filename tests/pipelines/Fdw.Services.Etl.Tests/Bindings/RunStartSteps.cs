using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Execution;
using Fdw.Operations.Abstractions.TypeCollections.Execution;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Etl.Execution;
using Moq;
using Reqnroll;
using Xunit;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of PipelineRunStarts.feature that start a run from inside another run and check what the starter opened, wrote, queued, recorded and
/// announced (FDW-1381). They replace xUnit cases this project held for the starter (FDW-9523).
/// </summary>
[Binding]
internal sealed class RunStartSteps(RunStarterScenario scenario)
{
    [When("the run starts the pipeline {string}")]
    public Task TheRunStarts(string pipeline) => Started(RunStarterScenario.Start(null, pipeline, false));

    [When("the run starts the pipeline {string} with {string} set to {string}")]
    public Task TheRunStartsWith(string pipeline, string parameter, string value)
        => Started(RunStarterScenario.Start(null, pipeline, false, new KeyValuePair<string, string>(parameter, value)));

    [When("the run starts the pipeline {string} and waits for it")]
    public Task TheRunStartsAndWaits(string pipeline) => Started(RunStarterScenario.Start(null, pipeline, true));

    [When("the run starts the pipeline by its id")]
    public Task TheRunStartsByItsId() => Started(RunStarterScenario.Start(RunStarterScenario.PipelineIdentity, null, false));

    [When("the run starts the pipeline stated by both its id and its name")]
    public Task TheRunStartsByBoth() => Started(RunStarterScenario.Start(RunStarterScenario.PipelineIdentity, "Consolidate", false));

    [When("the run starts the pipeline stated by neither its id nor its name")]
    public Task TheRunStartsByNeither() => Started(RunStarterScenario.Start(null, null, false));

    [When("the run starts the pipeline {string}, stated by a variable, for a person")]
    public Task TheRunStartsStatedByAVariable(string pipeline) => Started(RunStarterScenario.StatedByAVariable(pipeline));

    [Then("the starter accepts the start")]
    public void TheStartSucceeds() => Assert.True(Last().IsSuccess, Last().CurrentMessage);

    [Then("the start answers the run started")]
    public void TheStartAnswersTheRunStarted()
    {
        TheStartSucceeds();
        Assert.Equal(RunStarterScenario.Child, Last().ShouldHaveSucceeded());
    }

    [Then("the start is refused")]
    public void TheStartIsRefused() => Assert.True(Last().IsFailure);

    [Then("the start is refused, stating {string}")]
    public void TheStartIsRefusedStating(string text)
    {
        TheStartIsRefused();
        Assert.Contains(Last().Messages, message => message.Message.Contains(text, StringComparison.Ordinal));
    }

    [Then("the codes of the refused start are {string} and then {string}")]
    public void TheCodesOfTheRefusedStartAre(string first, string second)
        => Assert.Equal([first, second], Last().Messages.Select(message => message.Code));

    [Then("the start is refused, its first failure with the code {string} and the text {string}")]
    public void TheStartIsRefusedWithTheCode(string code, string text)
    {
        TheStartIsRefused();
        Assert.Equal(code, Last().FirstFailureMessage()?.Code);
        Assert.Equal(text, Last().CurrentMessage);
    }

    [Then("the run started was announced once as {string} by {string} to the organization {string}")]
    public void TheRunWasAnnouncedTo(string status, string pipeline, string organization)
        => scenario.Broadcaster.Verify(
            b => b.BroadcastStatusChange(pipeline, RunStarterScenario.Child, status, null, Guid.Parse(organization), It.IsAny<CancellationToken>()), Times.Once);

    [Then("the run started was announced once as {string} by {string} to no organization")]
    public void TheRunWasAnnouncedToNone(string status, string pipeline)
        => scenario.Broadcaster.Verify(b => b.BroadcastStatusChange(pipeline, RunStarterScenario.Child, status, null, null, It.IsAny<CancellationToken>()), Times.Once);

    [Then("one run was announced as {string}")]
    public void OneRunWasAnnounced(string status)
        => scenario.Broadcaster.Verify(
            b => b.BroadcastStatusChange(It.IsAny<string>(), It.IsAny<Guid>(), status, It.IsAny<string?>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>()), Times.Once);

    [Then("one event was recorded, on the run started, of its parameters: {string}, given")]
    public void OneEventWasRecordedGiven(string parameter) => ParametersEventHolds(parameter, true);

    [Then("one event was recorded, on the run started, of its parameters: {string}, not given")]
    public void OneEventWasRecordedNotGiven(string parameter) => ParametersEventHolds(parameter, false);

    [Then("no event was recorded")]
    public void NoEventWasRecorded() => Assert.Empty(scenario.Events);

    [Then("the tracker opened one job, {string} and more, of the pipeline in the tenant, under the run that started it and in its correlation, from the source {string}")]
    public void TheTrackerOpenedOneJob(string prefix, string source)
        => scenario.Tracker.Verify(
            t => t.CreateItem(
                ExecutionItemTypes.Job, It.Is<string>(n => n.StartsWith(prefix, StringComparison.Ordinal)), RunStarterScenario.Tenant, RunStarterScenario.PipelineIdentity, null,
                RunStarterScenario.Parent, RunStarterScenario.Parent.ToString("N"), source, It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<CancellationToken>()),
            Times.Once);

    [Then("the starter opened no run")]
    public void TheTrackerOpenedNoRun()
        => scenario.Tracker.Verify(
            t => t.CreateItem(
                It.IsAny<IExecutionItemType>(), It.IsAny<string>(), It.IsAny<Guid?>(), It.IsAny<Guid?>(), It.IsAny<DateTimeOffset?>(), It.IsAny<Guid?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<IReadOnlyDictionary<string, object?>?>(), It.IsAny<CancellationToken>()),
            Times.Never);

    [Then("one request was queued, for the run started of the pipeline {string} in the tenant, with the roles {string}, from the source {string}, with {string} set to {string}")]
    public void OneRequestWasQueuedFor(string pipeline, string roles, string source, string parameter, string value)
    {
        var request = Assert.Single(scenario.Enqueued);
        Assert.Equal(RunStarterScenario.Child, request.ExecutionId);
        Assert.Equal(RunStarterScenario.PipelineIdentity, request.PipelineId);
        Assert.Equal(pipeline, request.PipelineName);
        Assert.Equal(RunStarterScenario.Tenant, request.TenantId);
        Assert.Equal(roles.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), request.RunRoles);
        Assert.Equal(source, request.TriggerSource);
        Assert.Equal<object?>(value, Assert.IsAssignableFrom<IReadOnlyDictionary<string, object?>>(request.Parameters)[parameter]);
    }

    [Then("one request was queued, with {string} set to the number {int}")]
    public void OneRequestWasQueuedWithTheNumber(string parameter, int value)
        => Assert.Equal<object?>(value, Assert.IsAssignableFrom<IReadOnlyDictionary<string, object?>>(Assert.Single(scenario.Enqueued).Parameters)[parameter]);

    [Then("one request was queued")]
    public void OneRequestWasQueued() => Assert.Single(scenario.Enqueued);

    [Then("no request was queued")]
    public void NoRequestWasQueued() => Assert.Empty(scenario.Enqueued);

    [Then("one row was written")]
    public void OneRowWasWritten() => Assert.Single(scenario.Written);

    [Then("no row was written")]
    public void NoRowWasWritten() => Assert.Empty(scenario.Written);

    [Then("the pipeline was read once by its id and once by the name {string}")]
    public void ThePipelineWasReadByIdAndByName(string pipeline)
    {
        scenario.Pipelines.Verify(
            p => p.Get(RunStarterScenario.PipelineIdentity, ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()),
            Times.Once);
        scenario.Pipelines.Verify(
            p => p.Get(pipeline, ConfigurationLevels.WholeAggregate, It.Is<ConfigurationReadOptions>(o => !o.FillsMembers), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Then("the run started was completed once as failed with the code {string}")]
    public void TheRunStartedWasCompleted(string code)
        => scenario.Tracker.Verify(t => t.Complete(RunStarterScenario.Child, false, code, It.IsAny<string?>(), It.IsAny<CancellationToken>()), Times.Once);

    [Then("the run started was completed once as failed with the code {string}, stating {string}")]
    public void TheRunStartedWasCompletedStating(string code, string text)
        => scenario.Tracker.Verify(
            t => t.Complete(RunStarterScenario.Child, false, code, It.Is<string?>(message => message!.Contains(text, StringComparison.Ordinal)), It.IsAny<CancellationToken>()),
            Times.Once);

    [Then("the run started was completed once as failed with the code {string}, without {string}")]
    public void TheRunStartedWasCompletedWithout(string code, string absent)
        => scenario.Tracker.Verify(
            t => t.Complete(
                RunStarterScenario.Child, false, code, It.Is<string?>(message => message!.Length > 0 && !message.Contains(absent, StringComparison.Ordinal)), It.IsAny<CancellationToken>()),
            Times.Once);

    [Then("the completion of the run started was registered once and released once")]
    public void TheCompletionWasRegisteredAndReleased()
    {
        scenario.Signaler.Verify(s => s.Register(RunStarterScenario.Child), Times.Once);
        TheCompletionWasReleased();
    }

    [Then("the completion of the run started was released once")]
    public void TheCompletionWasReleased() => scenario.Signaler.Verify(s => s.Deregister(RunStarterScenario.Child), Times.Once);

    private async Task Started(Fdw.Services.Etl.Abstractions.Execution.PipelineRunStart start)
        => scenario.Starts.Add(await scenario.Starter.Start(start, TestContext.Current.CancellationToken));

    private Result<Guid> Last() => scenario.Starts[^1];

    private void ParametersEventHolds(string parameter, bool given)
    {
        // What the run was given rides on its request to the run's own records writer (FDW-9639); the start records no event of its own.
        Assert.Empty(scenario.Events);
        var queued = Assert.Single(scenario.Enqueued);
        Assert.Equal(RunStarterScenario.Child, queued.ExecutionId);
        var entry = Assert.Single(Assert.IsAssignableFrom<IReadOnlyList<IReadOnlyDictionary<string, object?>>>(Assert.IsAssignableFrom<IReadOnlyDictionary<string, object?>>(queued.GivenParameters)["parameters"]));
        Assert.Equal<object?>(parameter, entry["name"]);
        Assert.Equal<object?>(given, entry["given"]);
    }
}
