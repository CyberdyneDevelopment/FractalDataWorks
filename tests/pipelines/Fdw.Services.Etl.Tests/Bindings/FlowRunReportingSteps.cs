using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Messages;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Flow;
using Fdw.Services.Etl.Tests.Flow;
using Reqnroll;
using Xunit;
using static Fdw.Services.Etl.Tests.Flow.FlowTestKit;

namespace Fdw.Services.Etl.Tests.Bindings;

/// <summary>
/// The steps of FlowRunReporting.feature (FDW-1602, FDW-2060, FDW-3784, FDW-3880, FDW-9639): a flow run by the executor, and a run of steps reported to a
/// reporter that writes lines or one that keeps the tree of records. They replace the xUnit cases of FlowReportingTests.
/// </summary>
[Binding]
internal sealed class FlowRunReportingSteps
{
    private readonly RecordingFlowReporter _lines = new();
    private readonly TreeFlowReporter _tree = new();
    private Result<FlowRunReport>? _executed;
    private Result? _ran;

    [When("the executor runs a source {string} of {int} rows in batches of {int} into a sink {string}")]
    public async Task TheExecutorRunsASource(string source, int rows, int batch, string sink)
    {
        var (destination, _) = Sink(sink);
        _executed = await new FlowExecutor().Run(Graph([Source(source, rows, batchSize: batch), destination], [Link(source, sink)]), Options(), TestContext.Current.CancellationToken);
    }

    [When("the executor runs the sources {string} and {string} into the sinks {string} and {string}, in stages 1 and 2")]
    public async Task TheExecutorRunsTwoStages(string a, string b, string first, string second)
        => _executed = await new FlowExecutor().Run(TwoStages(a, b, first, second), Options(), TestContext.Current.CancellationToken);

    [Then("the executed flow succeeded")]
    public void TheExecutedFlowSucceeded()
    {
        var executed = Assert.IsAssignableFrom<Result<FlowRunReport>>(_executed);
        Assert.True(executed.IsSuccess, executed.CurrentMessage);
    }

    [Then("the executor reported the components {string}")]
    public void TheExecutorReportedTheComponents(string names)
        => Assert.Equal(List(names), Executed().Components.Select(component => component.Name).OrderBy(name => name, StringComparer.Ordinal));

    [Then("every component the executor reported succeeded and ended no earlier than it started")]
    public void EveryComponentSucceeded() => Assert.All(Executed().Components, component => Assert.True(component.Succeeded && component.EndedAt >= component.StartedAt));

    [Then("the component {string} started no earlier than the component {string} ended")]
    public void TheComponentStartedAfter(string later, string earlier)
        => Assert.True(Component(later).StartedAt >= Component(earlier).EndedAt);

    [When("a tracked run runs the step {string}, which runs the step {string}")]
    public async Task ATrackedRunRunsNestedSteps(string outer, string inner)
    {
        var innerStep = new StubFlowStep(inner, (_, _) => Task.FromResult<Result>(Result.Succeeded()));
        var outerStep = new StubFlowStep(outer, (context, token) => new FlowPipeline("body", [innerStep]).Run(context, token));
        _ran = await new FlowPipeline("run", [outerStep]).Run(Context(_lines), TestContext.Current.CancellationToken);
    }

    [When("a tracked run runs the step {string}, which fails")]
    public async Task ATrackedRunRunsAFailingStep(string step)
        => _ran = await new FlowPipeline("run", [new StubFlowStep(step, (_, _) => Task.FromResult<Result>(Failure.From(new GenericMessage("no"))))])
            .Run(Context(_lines), TestContext.Current.CancellationToken);

    [When("a tracked run runs a flow whose component {string}, between a source and a sink, fails")]
    public async Task ATrackedRunRunsAFailingFlow(string component)
    {
        var failing = new ScriptedComponent(component, ["input"], ["output"], (_, _) => Task.FromResult<Result>(Failure.From(new GenericMessage("no"))));
        var (sink, _) = Sink("dst");
        var graph = Graph([Source("src", 6), failing, sink], [Link("src", component), Link(component, "dst")]);
        _ran = await new FlowPipeline("run", [new FlowStageStep("flow", graph)]).Run(Context(_lines), TestContext.Current.CancellationToken);
    }

    [When("a tracked run runs a flow whose source waits, and the caller cancels the run")]
    public Task TheCallerCancels() => RunWaitingFlow(Context(_lines));

    [When("a tracked run runs a flow whose source waits, and the host stops the run")]
    public Task TheHostStops()
        => RunWaitingFlow(new FlowStepContext(
            new FlowVariables(), new FlowExecutor(), new FlowRunOptions { LinkCapacity = 2 }, null, null, _lines, null, new PipelineRunPauseGate(() => true)));

    [When("an untracked run runs the step {string}")]
    public async Task AnUntrackedRunRuns(string step)
        => _ran = await new FlowPipeline("run", [new StubFlowStep(step, (_, _) => Task.FromResult<Result>(Result.Succeeded()))])
            .Run(Context(null), TestContext.Current.CancellationToken);

    [When("a tracked run runs a flow of a source of {int} rows into a sink")]
    public async Task ATrackedRunRunsAFlow(int rows)
    {
        var (sink, _) = Sink("dst");
        var step = new FlowStageStep("flow", Graph([Source("src", rows), sink], [Link("src", "dst")]));
        _ran = await new FlowPipeline("run", [step]).Run(Context(_lines), TestContext.Current.CancellationToken);
    }

    [When("a tracked run runs the sources {string} and {string} into the sinks {string} and {string}, in stages 1 and 2")]
    public async Task ATrackedRunRunsTwoStages(string a, string b, string first, string second)
        => _ran = await new FlowPipeline("run", [new FlowStageStep("flow", TwoStages(a, b, first, second))]).Run(Context(_tree), TestContext.Current.CancellationToken);

    [When("a tracked run runs a source into a sink with no stage, and the action {string} in stage 1")]
    public async Task ATrackedRunRunsAnAction(string action)
    {
        var (sink, _) = Sink("dst");
        var component = new FlowActionComponent(new StubFlowStep(action, (_, _) => Task.FromResult<Result>(Result.Succeeded())));
        var graph = new FlowGraph([Source("src", 4), sink, component], [Link("src", "dst")], [], [new FlowStage(action, 1)]);
        _ran = await new FlowPipeline("run", [new FlowStageStep("flow", graph)]).Run(Context(_tree), TestContext.Current.CancellationToken);
    }

    [When("a tracked run runs the loop {string} from {int} to {int} over the step {string}")]
    public async Task ATrackedRunRunsALoop(string loop, int from, int to, string step)
    {
        var inner = new StubFlowStep(step, (_, _) => Task.FromResult<Result>(Result.Succeeded()));
        _ran = await new FlowPipeline("run", [new FlowForLoop(loop, "i", from, to, 1, [inner])]).Run(Context(_tree), TestContext.Current.CancellationToken);
    }

    [Then("the reported run succeeded")]
    public void TheReportedRunSucceeded()
    {
        var ran = Assert.IsAssignableFrom<Result>(_ran);
        Assert.True(ran.IsSuccess, ran.CurrentMessage);
    }

    [Then("the reported run failed")]
    public void TheReportedRunFailed() => Assert.True(Assert.IsAssignableFrom<Result>(_ran).IsFailure);

    // 2.0 (FDW-6067): a run stopped by a cancel, the caller's or the host's, did not fail; it answers the cancel whole.
    [Then("the reported run was cancelled")]
    public void TheReportedRunWasCancelled()
    {
        var ran = Assert.IsAssignableFrom<Result>(_ran);
        Assert.True(ran.IsCancelled, ran.CurrentMessage);
    }

    [Then("the reporter was told {string}")]
    public void TheReporterWasTold(string calls) => Assert.Equal(List(calls), _lines.Calls);

    [Then("the records started are {string}")]
    public void TheRecordsStartedAre(string names) => Assert.Equal(List(names), _tree.Started.Select(started => started.Name));

    [Then("every record started is at the top of the run")]
    public void EveryRecordIsAtTheTop() => Assert.All(_tree.Started, started => Assert.Null(started.Parent));

    [Then("the records' flows are {string}")]
    public void TheRecordsFlowsAre(string events) => Assert.Equal(List(events), _tree.Events);

    [Then("the record {string} is under the record {string}")]
    public void TheRecordIsUnder(string child, string parent)
        => Assert.Equal(_tree.Started.Single(started => Is(started.Name, parent)).Id, _tree.Started.Single(started => Is(started.Name, child)).Parent);

    [Then("every record {string} starts with is under the record {string}")]
    public void EveryRecordStartingWithIsUnder(string prefix, string parent)
    {
        var under = _tree.Started.Single(started => Is(started.Name, parent)).Id;
        Assert.All(_tree.Started.Where(started => started.Name.StartsWith(prefix, StringComparison.Ordinal)), started => Assert.Equal(under, started.Parent));
    }

    [Then("each record {string} is under the round before it")]
    public void EachRecordIsUnderTheRoundBeforeIt(string name)
        => Assert.Equal(
            _tree.Started.Where(started => started.Name.StartsWith("Round", StringComparison.Ordinal)).Select(started => (Guid?)started.Id),
            _tree.Started.Where(started => Is(started.Name, name)).Select(started => started.Parent));

    private static FlowStepContext Context(IFlowReporter? reporter) =>
        new(new FlowVariables(), new FlowExecutor(), new FlowRunOptions { LinkCapacity = 2 }, null, null, reporter, null);

    private static FlowGraph TwoStages(string a, string b, string first, string second)
    {
        var (firstSink, _) = Sink(first);
        var (secondSink, _) = Sink(second);
        return new FlowGraph(
            [Source(a, 4), Source(b, 4), firstSink, secondSink],
            [Link(a, first), Link(b, second)],
            [],
            [new FlowStage(a, 1), new FlowStage(first, 1), new FlowStage(b, 2), new FlowStage(second, 2)]);
    }

    private static List<string> List(string values) => [.. values.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    private static bool Is(string name, string expected) => string.Equals(name, expected, StringComparison.Ordinal);

    // A flow whose source waits until the run's token ends, and answers the end with a failure, as a component that is stopped does.
    private async Task RunWaitingFlow(FlowStepContext context)
    {
        var waiting = new ScriptedComponent("src", [], ["output"], async (_, token) =>
        {
            // Why WhenAny: the cancel ends the wait without throwing, and the component answers it with a failure.
            await Task.WhenAny(Task.Delay(Timeout.Infinite, token));
            return Failure.From(new GenericMessage("stopped"));
        });
        var (sink, _) = Sink("dst");
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var run = new FlowPipeline("run", [new FlowStageStep("flow", Graph([waiting, sink], [Link("src", "dst")]))]).Run(context, cancel.Token);
        await Task.Delay(100, TestContext.Current.CancellationToken);
        await cancel.CancelAsync();
        _ran = await run;
    }

    private FlowRunReport Executed() => Assert.IsType<FlowRunReport>(Assert.IsAssignableFrom<Result<FlowRunReport>>(_executed).ShouldHaveSucceeded());

    private FlowComponentReport Component(string name) => Executed().Components.Single(component => Is(component.Name, name));
}
