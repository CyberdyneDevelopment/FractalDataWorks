using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Graphs;
using Reqnroll;
using Xunit;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of ExecutionFlowReports.feature that build a flow's report, finish the flow on its stage, and read the events recorded: one per component
/// and per link, the totals, the rejected rows and a destination's commit (FDW-1602). They replace xUnit cases this project held for the reporter
/// (FDW-9523).
/// </summary>
[Binding]
internal sealed class FlowEventSteps(FlowReportScenario scenario)
{
    [Given("the flow's links")]
    public void TheFlowsLinks(DataTable links) => scenario.Links.AddRange(LinksOf(links));

    [Given("the links arriving from earlier stages")]
    public void TheLinksArriving(DataTable links) => scenario.Arriving = [.. LinksOf(links)];

    [Given("the flow's components, in seconds from its start")]
    public void TheFlowsComponents(DataTable components)
        => scenario.Components.AddRange(components.Rows.Select(row => string.IsNullOrEmpty(row["stage"])
            ? new FlowComponentReport(row["component"], At(row["started"]), At(row["ended"]), bool.Parse(row["succeeded"]))
            : new FlowComponentReport(row["component"], At(row["started"]), At(row["ended"]), bool.Parse(row["succeeded"]), int.Parse(row["stage"], CultureInfo.InvariantCulture))));

    [Given("the component {string} caused the failure")]
    public void TheComponentCausedTheFailure(string component) => scenario.FailedComponent = component;

    [Given("the component {string} rejected {int} rows through {string}, for the reasons")]
    public void TheComponentRejected(string component, int count, string output, DataTable reasons)
        => scenario.Rejections = [new FlowRejection(component, output, count, [.. reasons.Rows.Select(row => new FlowRejectionReason(row["reason"], long.Parse(row["count"], CultureInfo.InvariantCulture)))])];

    [Given("the flow ran for {int} milliseconds")]
    public void TheFlowRanFor(int milliseconds) => scenario.Elapsed = TimeSpan.FromMilliseconds(milliseconds);

    [When("the flow finishes on the stage")]
    public async Task TheFlowFinishes() => await scenario.Reporter.FlowFinished(await scenario.StageRecord(), scenario.Report, TestContext.Current.CancellationToken);

    [When("the stage records what its destination committed")]
    public async Task TheStageRecordsTheCommit(DataTable commit)
    {
        var row = Assert.Single(commit.Rows);
        await scenario.Reporter.DestinationCommitted(
            await scenario.StageRecord(),
            new DestinationCommit(
                row["destination"], long.Parse(row["rows"], CultureInfo.InvariantCulture), bool.Parse(row["target emptied"]), bool.Parse(row["whole set"]),
                bool.Parse(row["repeats to the same result"])),
            TestContext.Current.CancellationToken);
    }

    [Given("the run's queue holds {int} record(s)")]
    public void TheQueueHolds(int records) => scenario.QueueCapacity = records;

    [Given("the tracker holds each event until it is let go")]
    public void TheTrackerHoldsEvents() => scenario.HoldEvents();

    [When("the destination {string} commits {string} rows in turn")]
    public async Task TheDestinationCommitsInTurn(string destination, string rows)
    {
        var stage = await scenario.StageRecord();
        foreach (var count in List(rows))
        {
            await scenario.Reporter.DestinationCommitted(stage, Commit(destination, count), TestContext.Current.CancellationToken);
        }
    }

    [When("the destination {string} commits {string} rows in turn, without waiting")]
    public async Task TheDestinationCommitsWithoutWaiting(string destination, string rows)
    {
        var stage = await scenario.StageRecord();
        scenario.Reports.AddRange(List(rows).Select(count => scenario.Reporter.DestinationCommitted(stage, Commit(destination, count), TestContext.Current.CancellationToken)));
    }

    [When("the writer is writing it")]
    public Task TheWriterIsWritingIt() => scenario.FirstHeld.WaitAsync(TestContext.Current.CancellationToken);

    [Then("every report has returned")]
    public void EveryReportHasReturned() => Assert.All(scenario.Reports, report => Assert.True(report.IsCompleted));

    [When("the tracker lets the events go")]
    public Task TheTrackerLetsTheEventsGo() => scenario.LetEventsGo();

    [Then("the last report waits for room")]
    public void TheLastReportWaits() => Assert.False(scenario.Reports[^1].IsCompleted);

    [Then("the destination's commits were recorded in the order {string}")]
    public async Task TheCommitsWereRecordedInOrder(string rows)
    {
        await scenario.Settled();
        Assert.Equal(
            List(rows).Select(count => long.Parse(count, CultureInfo.InvariantCulture)),
            Of(ExecutionFlowReporter.DestinationCommittedEvent).Select(data => Assert.IsType<long>(data["rowsCommitted"])));
    }

    [Then("the events recorded on the stage are {string}")]
    public async Task TheEventsRecordedAre(string types)
    {
        await scenario.Settled();
        var stage = Assert.IsType<Guid>(scenario.Stage);
        Assert.All(scenario.Events, recorded => Assert.Equal(stage, recorded.ItemId));
        Assert.Equal(List(types), scenario.Events.Select(recorded => recorded.Type));
    }

    [Then("the stage's events were written in one batch")]
    public async Task TheEventsWereWrittenInOneBatch()
    {
        await scenario.Settled();
        Assert.Equal(scenario.Events.Count, Assert.Single(scenario.Batches));
    }

    [Then("the components were recorded in the order {string}")]
    public async Task TheComponentsWereRecordedInOrder(string components)
    {
        await scenario.Settled();
        Assert.Equal(List(components), Of(ExecutionFlowReporter.ComponentEvent).Select(data => data["component"] as string));
    }

    [Then("the component {string} states {string} at {int}")]
    public async Task TheComponentStatesTheNumber(string component, string key, int value)
    {
        await scenario.Settled();
        Assert.Equal<object?>((long)value, Component(component)[key]);
    }

    [Then("the component {string} states {string} as the stage number {int}")]
    public async Task TheComponentStatesTheStage(string component, string key, int value)
    {
        await scenario.Settled();
        Assert.Equal<object?>(value, Component(component)[key]);
    }

    [Then("the component {string} states {string} as true")]
    public async Task TheComponentStatesTrue(string component, string key)
    {
        await scenario.Settled();
        Assert.Equal<object?>(true, Component(component)[key]);
    }

    [Then("the component {string} states {string} as false")]
    public async Task TheComponentStatesFalse(string component, string key)
    {
        await scenario.Settled();
        Assert.Equal<object?>(false, Component(component)[key]);
    }

    [Then("the component {string} states no {string}")]
    public async Task TheComponentStatesNo(string component, string key)
    {
        await scenario.Settled();
        Assert.False(Component(component).ContainsKey(key));
    }

    [Then("the link to {string} states {string} at {int}")]
    public async Task TheLinkStatesTheNumber(string component, string key, int value)
    {
        await scenario.Settled();
        Assert.Equal<object?>(
            (long)value, Assert.Single(Of(ExecutionFlowReporter.LinkEvent), data => string.Equals(data["to"] as string, component, StringComparison.Ordinal))[key]);
    }

    [Then("the links recorded state the bytes {string}, in any order")]
    public async Task TheLinksStateTheBytes(string bytes)
    {
        await scenario.Settled();
        Assert.Equal(
            List(bytes).Select(value => long.Parse(value, CultureInfo.InvariantCulture)).Order(),
            Of(ExecutionFlowReporter.LinkEvent).Select(data => Assert.IsType<long>(data["bytes"])).Order());
    }

    [Then("one {string} event was recorded")]
    public async Task OneEventWasRecorded(string type)
    {
        await scenario.Settled();
        Assert.Single(Of(type));
    }

    [Then("{int} {string} event was recorded")]
    public async Task EventsWereRecorded(int count, string type)
    {
        await scenario.Settled();
        Assert.Equal(count, Of(type).Count());
    }

    [Then("no {string} event was recorded")]
    public async Task NoEventWasRecorded(string type)
    {
        await scenario.Settled();
        Assert.Empty(Of(type));
    }

    [Then("the {string} event has the text {string}")]
    public async Task TheEventHasTheText(string type, string text)
    {
        await scenario.Settled();
        Assert.Equal(text, Assert.Single(scenario.Events, recorded => Is(recorded, type)).Message);
    }

    [Then("the {string} event states {string} at {int}")]
    public async Task TheEventStatesTheNumber(string type, string key, int value)
    {
        await scenario.Settled();
        Assert.Equal<object?>((long)value, Event(type)[key]);
    }

    [Then("the {string} event states {string} as {string}")]
    public async Task TheEventStatesTheText(string type, string key, string value)
    {
        await scenario.Settled();
        Assert.Equal<object?>(value, Event(type)[key]);
    }

    [Then("the {string} event states {string} as true")]
    public async Task TheEventStatesTrue(string type, string key)
    {
        await scenario.Settled();
        Assert.Equal<object?>(true, Event(type)[key]);
    }

    [Then("the {string} event states {string} as false")]
    public async Task TheEventStatesFalse(string type, string key)
    {
        await scenario.Settled();
        Assert.Equal<object?>(false, Event(type)[key]);
    }

    [Then("the {string} event states no {string}")]
    public async Task TheEventStatesNo(string type, string key)
    {
        await scenario.Settled();
        Assert.False(Event(type).ContainsKey(key));
    }

    [Then("the {string} event states the reasons")]
    public async Task TheEventStatesTheReasons(string type, DataTable reasons)
    {
        await scenario.Settled();
        var stated = Assert.IsAssignableFrom<IReadOnlyList<IReadOnlyDictionary<string, object?>>>(Event(type)["reasons"]);
        Assert.Equal(reasons.Rows.Count, stated.Count);
        foreach (var (row, reason) in reasons.Rows.Zip(stated))
        {
            Assert.Equal<object?>(row["reason"], reason["reason"]);
            Assert.Equal<object?>(long.Parse(row["count"], CultureInfo.InvariantCulture), reason["count"]);
        }
    }

    private static DestinationCommit Commit(string destination, string rows) => new(destination, long.Parse(rows, CultureInfo.InvariantCulture), false, false, true);

    private static IEnumerable<FlowLinkCount> LinksOf(DataTable links)
        => links.Rows.Select(row => new FlowLinkCount(
            new FlowLink(row["from"], row["output"], row["to"], row["input"]),
            long.Parse(row["rows"], CultureInfo.InvariantCulture), long.Parse(row["batches"], CultureInfo.InvariantCulture), long.Parse(row["bytes"], CultureInfo.InvariantCulture)));

    private static DateTimeOffset At(string seconds) => FlowReportScenario.FlowStart.AddSeconds(int.Parse(seconds, CultureInfo.InvariantCulture));

    // The names a step lists, comma-separated.
    private static string[] List(string values) => values.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static bool Is(RecordedFlowEvent recorded, string type) => string.Equals(recorded.Type, type, StringComparison.Ordinal);

    private IEnumerable<IReadOnlyDictionary<string, object?>> Of(string type)
        => scenario.Events.Where(recorded => Is(recorded, type)).Select(recorded => Assert.IsAssignableFrom<IReadOnlyDictionary<string, object?>>(recorded.Data));

    private IReadOnlyDictionary<string, object?> Event(string type) => Assert.Single(Of(type));

    private IReadOnlyDictionary<string, object?> Component(string component)
        => Assert.Single(Of(ExecutionFlowReporter.ComponentEvent), data => string.Equals(data["component"] as string, component, StringComparison.Ordinal));
}
