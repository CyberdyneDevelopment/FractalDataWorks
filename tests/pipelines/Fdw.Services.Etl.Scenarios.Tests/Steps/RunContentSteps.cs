using System;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>Steps of RunContentAfterAChange.feature (FDW-11040).</summary>
[Binding]
internal sealed class RunContentSteps(ScenarioState state, RunPipelineState made)
{
    private const string Quick = "SELECT 1 AS Id";
    private const string Changed = "SELECT 2 AS Id";
    private const string Slow = "WAITFOR DELAY '00:00:30'; SELECT 1 AS Id";

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private string Main => "scn-content-" + state.Suffix;

    private string Other => "scn-content-other-" + state.Suffix;

    private object Single(string name, string script, bool approval = false, string overflow = "Refuse", object[]? parameters = null) =>
        RunPipelineBodies.Graph(
            name, made.Organization, [RunPipelineBodies.Source("read", script, 1)], ["read"], requireApprovalToRun: approval, overflowBehavior: overflow, parameters: parameters);

    private async Task Organization() => made.Organization = await HostCalls.OrganizationId(state, Cancel).ConfigureAwait(false);

    [Given("a pipeline whose runs wait for approval")]
    public async Task HeldPipeline()
    {
        await Organization().ConfigureAwait(false);
        await RunPipelineCalls.Make(state, made, Main, Single(Main, Quick, approval: true), Cancel).ConfigureAwait(false);
    }

    [Given("a slow pipeline that queues a second run")]
    public async Task QueueingPipeline()
    {
        await Organization().ConfigureAwait(false);
        await RunPipelineCalls.Make(state, made, Main, Single(Main, Slow, overflow: "Queue"), Cancel).ConfigureAwait(false);
    }

    [Given("a slow pipeline that then starts a second pipeline")]
    public async Task ParentAndChild()
    {
        await Organization().ConfigureAwait(false);
        await RunPipelineCalls.Make(state, made, Other, Single(Other, Quick), Cancel).ConfigureAwait(false);
        await RunPipelineCalls.Make(
            state, made, Main,
            RunPipelineBodies.Graph(Main, made.Organization, [RunPipelineBodies.Source("read", Slow, 1), RunPipelineBodies.Child(Other, 2)], ["read"]),
            Cancel).ConfigureAwait(false);
    }

    [Given("a pipeline that asks a question whose answer starts a second pipeline")]
    public async Task AskingPipeline()
    {
        await Organization().ConfigureAwait(false);
        await RunPipelineCalls.Make(state, made, Other, Single(Other, Quick, parameters: [RunPipelineBodies.AnswerParameter()]), Cancel).ConfigureAwait(false);
        await RunPipelineCalls.Make(state, made, Main, RunPipelineBodies.Graph(Main, made.Organization, [RunPipelineBodies.Ask(Other)], []), Cancel).ConfigureAwait(false);
    }

    [When("a run of the pipeline is started")]
    public async Task Started() => made.Execution = await HostCalls.Start(state, Main, Cancel).ConfigureAwait(false);

    [When("a second run of the pipeline is started while the first one runs")]
    public async Task SecondStarted()
    {
        var first = await HostCalls.Start(state, Main, Cancel).ConfigureAwait(false);
        await RunPipelineCalls.WaitForState(state, first, "Running", Cancel).ConfigureAwait(false);
        made.Execution = await HostCalls.Start(state, Main, Cancel).ConfigureAwait(false);
    }

    [When("the run waits for approval")]
    public Task WaitsForApproval() => RunPipelineCalls.WaitForState(state, made.Run, "AwaitingApproval", Cancel);

    [When("the run is running")]
    public Task Running() => RunPipelineCalls.WaitForState(state, made.Run, "Running", Cancel);

    [When("the run has completed")]
    public async Task Completed()
    {
        var run = await HostCalls.WaitForTheEnd(state, Main, made.Run, Cancel).ConfigureAwait(false);
        run.State.ShouldBe("Completed", $"{run.ResultCode} {run.ResultMessage}");
    }

    [When("what the pipeline reads is changed")]
    public Task HeldChanged() => RunPipelineCalls.Change(state, Main, Single(Main, Changed, approval: true), Cancel);

    [When("what the queueing pipeline reads is changed")]
    public Task QueueingChanged() => RunPipelineCalls.Change(state, Main, Single(Main, Changed, overflow: "Queue"), Cancel);

    [When("what the second pipeline reads is changed")]
    public Task OtherChanged() => RunPipelineCalls.Change(state, Other, Single(Other, Changed), Cancel);

    // The second pipeline of the question keeps the parameter the answer goes to.
    [When("what the second pipeline of the question reads is changed")]
    public Task AnsweredPipelineChanged() =>
        RunPipelineCalls.Change(state, Other, Single(Other, Changed, parameters: [RunPipelineBodies.AnswerParameter()]), Cancel);

    [When("the run is approved")]
    public async Task Approved() =>
        await state.ExpectAsync(HttpMethod.Post, $"/etl/executions/{made.Run}/approve", new { }, [200, 202, 204], Cancel).ConfigureAwait(false);

    [When("the question is answered")]
    public async Task Answered()
    {
        var listed = await state.ExpectAsync(HttpMethod.Get, "/answer-requests", null, [200], Cancel).ConfigureAwait(false);
        using var requests = listed.Json();
        var request = requests.RootElement.EnumerateArray().Single(item => item.GetProperty("executionId").GetGuid() == made.Run);
        made.Last = await state.SendAsync(
            HttpMethod.Post, $"/answer-requests/{request.GetProperty("id").GetGuid()}/answer", new { answer = "yes" }, Cancel).ConfigureAwait(false);
    }

    [Then("the waiting run fails with {string}")]
    public async Task FailsWith(string code)
    {
        var run = await HostCalls.WaitForTheEnd(state, Main, made.Run, Cancel).ConfigureAwait(false);
        run.State.ShouldBe("Failed", $"{run.ResultCode} {run.ResultMessage}");
        run.ResultCode.ShouldBe(code, run.ResultMessage);
    }

    [Then("the run of the second pipeline fails with {string}")]
    public Task ChildFailsWith(string code) =>
        RunPipelineCalls.WaitForARunWith(state, $"/etl/executions?rootId={made.Run}&take=100", Other, code, Cancel);

    [Then("the answer is refused with {string}")]
    public void AnswerRefused(string code)
    {
        var answer = made.Last ?? throw new InvalidOperationException("The scenario checks an answer before it asks for one.");
        answer.Status.ShouldBeGreaterThanOrEqualTo(400, answer.Body);
        answer.Body.ShouldContain(code);
    }
}
