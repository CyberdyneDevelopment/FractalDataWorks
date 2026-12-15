using System;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

[Binding]
internal sealed class EvaluationSteps(ScenarioState state)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    // The run a scenario started without waiting for it (FDW-9502).
    private Guid? _started;

    [Given("an Alert policy with one level, due at once")]
    public async Task GivenAnAlertPolicy() => state.AlertPolicyId = await MakePolicy(ScenarioBodies.AlertPolicy("scn-alert-" + state.Suffix)).ConfigureAwait(false);

    // A policy is made through POST /policies (FDW-9493), which answers it with its Id; it is kept for the scenario's end before anything else is asked.
    private async Task<Guid> MakePolicy(object body)
    {
        var answer = await state.ExpectAsync(HttpMethod.Post, "/policies", body, [201], Cancel).ConfigureAwait(false);
        using var created = answer.Json();
        var id = created.RootElement.GetProperty("id").GetGuid();
        state.Policies.Add(id);
        return id;
    }

    [Given("a pipeline of these components")]
    public async Task GivenAPipeline(DataTable components)
    {
        var name = "scn-pipeline-" + state.Suffix;
        _ = await state.ExpectAsync(HttpMethod.Post, "/pipelines/graph", ScenarioBodies.Pipeline(name, await HostCalls.OrganizationId(state, Cancel).ConfigureAwait(false), components), [201], Cancel).ConfigureAwait(false);

        // Why kept before the reads: a pipeline that was made is removed even when reading it fails.
        state.Pipeline = new Subject("Pipeline", name, Guid.Empty);
        state.Pipeline = state.Pipeline with { Id = await HostCalls.ReadPipelineId(state, name, Cancel).ConfigureAwait(false) };
        foreach (var (component, id) in await HostCalls.ReadComponentIds(state, name, Cancel).ConfigureAwait(false))
        {
            state.Components[component] = new Subject("Component", $"{name}/{component}", id);
        }
    }

    [Given("an evaluation {string} on the pipeline that alerts when its consecutive failures are {int}")]
    public Task GivenAPipelineEvaluation(string alias, int failures) =>
        Attach(
            alias, state.RunPipeline,
            ScenarioBodies.Evaluation(
                Named(alias), "PipelineRun", new { outcomes = new[] { "Failed" } },
                ScenarioBodies.Condition("consecutiveFailures", "Equal", failures), state.AlertPolicy));

    [Given("an evaluation {string} on the component {string} that alerts when it passes on fewer than {int} rows")]
    public Task GivenAnAlertOnRows(string alias, string component, int rows) =>
        Attach(
            alias, state.Component(component),
            ScenarioBodies.Evaluation(
                Named(alias), "ComponentIo", new { }, ScenarioBodies.Condition("rowsOut", "LessThan", rows), state.AlertPolicy));

    [Given("an evaluation {string} on the component {string} that stops the run when it passes on fewer than {int} rows")]
    public async Task GivenAStopOnRows(string alias, string component, int rows)
    {
        var stop = await MakePolicy(ScenarioBodies.StopRunPolicy("scn-stop-" + state.Suffix)).ConfigureAwait(false);
        await Attach(
            alias, state.Component(component),
            ScenarioBodies.Evaluation(Named(alias), "ComponentIo", new { }, ScenarioBodies.Condition("rowsOut", "LessThan", rows), stop)).ConfigureAwait(false);
    }

    // FDW-9501: Stated limits read no samples, so the first run already judges the rows the component passed against the high limit.
    [Given("an HCL-LCL evaluation {string} on the component {string} that alerts when its rows out are above {int}")]
    public Task GivenAnHclLclOnRows(string alias, string component, int highLimit) =>
        Attach(
            alias, state.Component(component),
            ScenarioBodies.Evaluation(
                Named(alias), "HclLcl", new { measuredFact = "rowsOut", limitSource = "Stated", highLimit }, ScenarioBodies.Condition("outside", "Equal", true),
                state.AlertPolicy));

    // FDW-9501: Computed limits read the samples the host keeps in ops.EvaluationSample, so the evaluation judges only once a run finds enough of them kept by
    // the runs before it: a write and a read through the real store on the real OpsDb. Each run passes the same rows, so the limits hold the value and the rule
    // does not fire.
    [Given("a Computed HCL-LCL evaluation {string} on the component {string} that needs {int} samples of its rows out")]
    public Task GivenAComputedHclLclOnRows(string alias, string component, int samples) =>
        Attach(
            alias, state.Component(component),
            ScenarioBodies.Evaluation(
                Named(alias), "HclLcl", new { measuredFact = "rowsOut", limitSource = "Computed", sigmaMultiplier = 3, sampleCount = samples, minimumSamples = samples },
                ScenarioBodies.Condition("outside", "Equal", true), state.AlertPolicy));

    // FDW-9502: a Stated run limit is judged by the ETL host's ExecutionMonitor sweep while the run runs; nothing ends the run first, so the sweep is the only judge.
    [Given("an ExecutionMonitor evaluation {string} on the pipeline that alerts when a run overruns {int} seconds")]
    public Task GivenAnExecutionMonitorOnThePipeline(string alias, int seconds) =>
        Attach(
            alias, state.RunPipeline,
            ScenarioBodies.Evaluation(
                Named(alias), "ExecutionMonitor", new { expectationSource = "Stated", runWithinSeconds = seconds }, ScenarioBodies.Condition("overrun", "Equal", true),
                state.AlertPolicy));

    [When("the pipeline is started")]
    public async Task WhenThePipelineIsStarted() => _started = await HostCalls.Start(state, state.RunPipeline.Name, Cancel).ConfigureAwait(false);

    [Then("the started run ends {string}")]
    public async Task ThenTheStartedRunEnds(string ending)
    {
        state.Run = await HostCalls.WaitForTheEnd(state, state.RunPipeline.Name, Assert.IsType<Guid>(_started), Cancel).ConfigureAwait(false);
        Assert.True(string.Equals(state.Run.State, ending, StringComparison.Ordinal), $"{state.Run.ResultCode} {state.Run.ResultMessage}");
    }

    // Why "not equal to none": a component reports a result code only when it fails, and no code is the text none, so the rule fires on any code.
    [Given("an evaluation {string} on the component {string} that alerts on any result code")]
    public Task GivenAnAlertOnAnyCode(string alias, string component) =>
        Attach(
            alias, state.Component(component),
            ScenarioBodies.Evaluation(
                Named(alias), "ComponentIo", new { }, ScenarioBodies.Condition("resultCode", "NotEqual", "none"), state.AlertPolicy));

    // Why (FDW-8238): the ETL host learns a policy written on the API host only at its next cache-change poll, and a rule that fires before it finds no policy.
    [Given("the policy has had time to reach the host that runs the pipeline")]
    public static Task GivenThePolicyHasReachedTheHost() => Task.Delay(ScenarioHost.Seconds(ScenarioHost.SettleVariable), Cancel);

    [When("the pipeline is run")]
    public async Task WhenThePipelineIsRun() =>
        state.Run = await HostCalls.RunToItsEnd(state, state.RunPipeline.Name, Cancel).ConfigureAwait(false);

    [When("the pipeline is run {int} more times")]
    public async Task WhenThePipelineIsRunAgain(int times)
    {
        for (var run = 0; run < times; run++)
        {
            state.Run = await HostCalls.RunToItsEnd(state, state.RunPipeline.Name, Cancel).ConfigureAwait(false);
            Assert.True(string.Equals(state.Run?.State, "Completed", StringComparison.Ordinal), $"run {run + 2} ended {state.Run?.State}: {state.Run?.ResultMessage}");
        }
    }

    [Then("the pipeline answers the evaluation {string}")]
    public Task ThenThePipelineAnswersIt(string alias) => Answers(state.RunPipeline, alias);

    [Then("the component {string} answers the evaluation {string}")]
    public Task ThenTheComponentAnswersIt(string component, string alias) => Answers(state.Component(component), alias);

    [Then("the run ends {string}")]
    public void ThenTheRunEnds(string ending) =>
        state.Run.ShouldNotBeNull().State.ShouldBe(ending, $"{state.Run?.ResultCode} {state.Run?.ResultMessage}");

    [Then("the run's message states the evaluation {string}")]
    public void ThenTheMessageStatesIt(string alias) =>
        state.Run.ShouldNotBeNull().ResultMessage.ShouldNotBeNull().ShouldContain(state.Evaluation(alias));

    [Then("an alert is open for the pipeline under {string}")]
    public Task ThenAPipelineAlertIsOpen(string alias) => Open(state.RunPipeline, alias);

    [Then("an alert is open for the component {string} under {string}")]
    public Task ThenAComponentAlertIsOpen(string component, string alias) => Open(state.Component(component), alias);

    // Why the level says the notification was sent: the host moves an alert to a level only after the level's notification service took the send.
    [Then("the alert under {string} reaches level {int}")]
    public async Task ThenTheAlertReachesLevel(string alias, int level) =>
        _ = await HostCalls.WaitForAlert(
            state, Alerted(alias), state.Evaluation(alias), alert => alert.CurrentLevel >= level, $"at level {level}", Cancel).ConfigureAwait(false);

    [Then("no alert is raised for the pipeline or for its component {string}")]
    public async Task ThenNoAlertIsRaised(string component)
    {
        // Why a wait before looking: a run's history is judged after the run is recorded as ended.
        await Task.Delay(ScenarioHost.Seconds(ScenarioHost.SettleVariable), Cancel).ConfigureAwait(false);

        (await HostCalls.Alerts(state, state.RunPipeline, Cancel).ConfigureAwait(false)).ShouldBeEmpty();
        (await HostCalls.Alerts(state, state.Component(component), Cancel).ConfigureAwait(false)).ShouldBeEmpty();
    }

    [Then("the alert under {string} states the result code the component failed with")]
    public async Task ThenTheAlertStatesTheCode(string alias)
    {
        var alert = await HostCalls.WaitForAlert(state, Alerted(alias), state.Evaluation(alias), _ => true, "found", Cancel).ConfigureAwait(false);

        // A result code is a domain and a number, such as SERVICES-31000.
        alert.Message.ShouldMatch(@"resultCode = \S+-\d+");
    }

    private string Named(string alias) => $"scn-{alias}-{state.Suffix}";

    private Subject Alerted(string alias) =>
        state.Alerted.TryGetValue(alias, out var subject)
            ? subject
            : throw new InvalidOperationException($"The scenario asks about the alert under '{alias}' before it finds it open.");

    private async Task Attach(string alias, Subject subject, object evaluation)
    {
        var name = Named(alias);
        _ = await state.ExpectAsync(HttpMethod.Post, "/evaluations", evaluation, [200, 201], Cancel).ConfigureAwait(false);
        state.Evaluations[alias] = name;
        _ = await state.ExpectAsync(
            HttpMethod.Post, $"/evaluations/{name}/subjects/{subject.Kind}/{subject.Id}", new { }, [200, 204], Cancel).ConfigureAwait(false);
        state.Attachments.Add(new Attachment(name, subject));
    }

    private async Task Answers(Subject subject, string alias)
    {
        var answer = await state.ExpectAsync(HttpMethod.Get, $"/subjects/{subject.Kind}/{subject.Id}/evaluations", null, [200], Cancel).ConfigureAwait(false);
        using var evaluations = answer.Json();

        evaluations.RootElement.EnumerateArray().Select(item => item.GetProperty("name").GetString()).ShouldContain(state.Evaluation(alias));
    }

    private async Task Open(Subject subject, string alias)
    {
        _ = await HostCalls.WaitForAlert(
            state, subject, state.Evaluation(alias), alert => !string.Equals(alert.State, "Resolved", StringComparison.Ordinal), "open", Cancel)
            .ConfigureAwait(false);
        state.Alerted[alias] = subject;
    }
}
