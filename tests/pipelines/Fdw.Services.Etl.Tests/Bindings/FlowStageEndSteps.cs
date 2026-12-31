using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Fdw.MessageLogging;
using Fdw.Messages;
using Fdw.Operations.Abstractions.TypeCollections.ExecutionStateOptions;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Flow;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Etl.Tests.Flow;
using Microsoft.Extensions.Logging;
using Reqnroll;
using Xunit;
using static Fdw.Services.Etl.Tests.Flow.FlowTestKit;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of FlowStageEnds.feature (FDW-9639): a level of two stages run by the real executor, or by one that does not tell when a stage ends, and
/// reported through the run's generated writer over the real reporter and the tracker of <see cref="FlowReportScenario"/>. The component in stage 2 reads,
/// through the writer's seam, which records the tracker had ended when it ran.
/// </summary>
[Binding]
internal sealed class FlowStageEndSteps(FlowReportScenario scenario)
{
    private static readonly Dictionary<string, int> LogLines = new(StringComparer.Ordinal)
    {
        ["StageClosedAtFlowEnd"] = 99641,
    };

    private IReadOnlyList<ClosedFlowStage>? _seen;
    private Result? _ran;
    private DateTimeOffset _levelEnded;

    [When("a tracked level runs the source {string} into the sink {string} in stage 1, and the component {string} in stage 2")]
    public Task ALevelRuns(string source, string sink, string probe) => Run(new FlowExecutor(), Level(Source(source, 4), sink, probe));

    [When("a tracked level runs the source {string} into the sink {string} in stage 1, and the component {string} in stage 2, on an executor that does not tell when a stage ends")]
    public Task ALevelRunsUntold(string source, string sink, string probe) => Run(new StageStartsOnlyExecutor(), Level(Source(source, 4), sink, probe));

    [When("a tracked level runs the failing component {string} in stage 1, and the component {string} in stage 2")]
    public Task ALevelRunsAFailingStage(string failing, string probe)
        => Run(
            new FlowExecutor(),
            Level(new ScriptedComponent(failing, [], ["output"], (_, _) => Task.FromResult<Result>(Failure.From(new GenericMessage("no")))), $"{failing} sink", probe));

    [Then("the level succeeded")]
    public void TheLevelSucceeded()
    {
        var ran = Assert.IsAssignableFrom<Result>(_ran);
        Assert.True(ran.IsSuccess, ran.CurrentMessage);
    }

    [Then("the level failed")]
    public void TheLevelFailed() => Assert.True(Assert.IsAssignableFrom<Result>(_ran).IsFailure);

    [Then("when {string} ran, the record {string} was already completed")]
    public void TheRecordWasCompletedWhenTheProbeRan(string probe, string record)
    {
        Assert.Contains(probe, Components(Record("Stage 2")).Keys);
        Assert.Single(Assert.IsAssignableFrom<IReadOnlyList<ClosedFlowStage>>(_seen), closed => closed.ItemId == Record(record) && Is(closed.State, ExecutionStateTypes.Completed));
    }

    [Then("the record {string} ended when its last component ended, no later than {string} started")]
    public void TheRecordEndedBefore(string record, string later)
    {
        var ended = EndedWithItsLastComponent(record);
        Assert.True(ended <= Components(Record("Stage 2"))[later].StartedAt, $"'{record}' ended at {ended:o}, after '{later}' started");
    }

    [Then("the record {string} ended when its last component ended")]
    public void TheRecordEndedWithItsLastComponent(string record) => EndedWithItsLastComponent(record);

    [Then("each stage record was ended once")]
    public void EachStageRecordWasEndedOnce()
    {
        Assert.NotEmpty(scenario.Opened);
        Assert.All(scenario.Opened, opened => Assert.Single(scenario.Closed, closed => closed.ItemId == opened.Start.Id));
        Assert.Equal(scenario.Opened.Count, scenario.Closed.Count);
    }

    [Then("the level's end logged no record it had to end")]
    public void TheLevelsEndLoggedNoRecord() => Assert.Empty(scenario.Log.Of(LogLines["StageClosedAtFlowEnd"]));

    [Then("the level's end logged {string} {int} times, at {word}")]
    public void TheLevelsEndLogged(string line, int count, string level)
    {
        var lines = scenario.Log.Of(LogLines[line]);
        Assert.Equal(count, lines.Count);
        Assert.All(lines, logged => Assert.Equal(Enum.Parse<LogLevel>(level), logged.Level));
    }

    [Then("the records {string} were completed with the level's end, after every component ended")]
    public void TheRecordsWereCompletedWithTheLevelsEnd(string records)
    {
        var last = scenario.Events.Where(recorded => Is(recorded.Type, ExecutionFlowReporter.ComponentEvent)).Max(recorded => Moment(recorded, "endedAt"));
        Assert.All(records.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), record =>
        {
            var closed = Closed(record);
            Assert.True(Is(closed.State, ExecutionStateTypes.Completed), closed.State.Name);
            Assert.InRange(closed.CompletedAt, last, _levelEnded);
        });
    }

    [Then("the record {string} was failed once")]
    public void TheRecordWasFailedOnce(string record) => Assert.True(Is(Closed(record).State, ExecutionStateTypes.Failed), Closed(record).State.Name);

    [Then("no record {string} was opened")]
    public void NoRecordWasOpened(string record) => Assert.DoesNotContain(scenario.Opened, opened => Is(opened.Start.Name, record));

    private static bool Is(string? stated, string expected) => string.Equals(stated, expected, StringComparison.Ordinal);

    private static bool Is(IExecutionStateType state, IExecutionStateType expected) => ReferenceEquals(state, expected);

    private static DateTimeOffset Moment(RecordedFlowEvent recorded, string field)
        => DateTimeOffset.Parse(Assert.IsType<string>(recorded.Data?[field]), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    // A level of two stages: the first component and its sink in stage 1, and in stage 2 a component that reads, once everything reported before it is
    // written, which records the tracker had ended, and its sink.
    private FlowGraph Level(IFlowComponent first, string firstSink, string probe)
    {
        var (sink, _) = Sink(firstSink);
        var (probed, _) = Sink($"{probe} sink");
        var reader = new ScriptedComponent(probe, [], ["output"], async (_, token) =>
        {
            await scenario.Writer.Flushed(token);
            _seen = [.. scenario.Closed];
            return Result.Succeeded();
        });
        return new FlowGraph(
            [first, sink, reader, probed],
            [Link(first.Name, firstSink), Link(probe, probed.Name)],
            [],
            [new FlowStage(first.Name, 1), new FlowStage(firstSink, 1), new FlowStage(probe, 2), new FlowStage(probed.Name, 2)]);
    }

    private async Task Run(IFlowExecutor executor, FlowGraph graph)
    {
        var context = new FlowStepContext(new FlowVariables(), executor, new FlowRunOptions { LinkCapacity = 2 }, null, null, scenario.Reporter, null);
        _ran = await new FlowPipeline("run", [new FlowStageStep("flow", graph, scenario.Log.ForOwner<Etl.Graphs.Building.FlowBuildContext>())]).Run(context, TestContext.Current.CancellationToken);
        _levelEnded = DateTimeOffset.UtcNow;
        await scenario.Settled();
    }

    private Guid Record(string name) => Assert.Single(scenario.Opened, opened => Is(opened.Start.Name, name)).Start.Id;

    private ClosedFlowStage Closed(string record) => Assert.Single(scenario.Closed, closed => closed.ItemId == Record(record));

    // The components recorded on a stage's record, by name: when each started and ended.
    private Dictionary<string, (DateTimeOffset StartedAt, DateTimeOffset EndedAt)> Components(Guid record)
        => scenario.Events
            .Where(recorded => recorded.ItemId == record && Is(recorded.Type, ExecutionFlowReporter.ComponentEvent))
            .ToDictionary(recorded => Assert.IsType<string>(recorded.Data?["component"]), recorded => (Moment(recorded, "startedAt"), Moment(recorded, "endedAt")), StringComparer.Ordinal);

    // Why the end of the stage's last component: the stage ends when every one of its components has finished, and its record keeps that end (FDW-9639).
    private DateTimeOffset EndedWithItsLastComponent(string record)
    {
        var closed = Closed(record);
        Assert.Equal(Components(Record(record)).Values.Max(component => component.EndedAt), closed.CompletedAt);
        return closed.CompletedAt;
    }
}
