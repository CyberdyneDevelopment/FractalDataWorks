using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>Steps of TurnedOffPipelines.feature (FDW-11088).</summary>
[Binding]
internal sealed class TurnedOffSteps(ScenarioState state, RunPipelineState made)
{
    private const string Code = "PIPELINERUNS-20835";
    private const string Fails = "SELECT 1/0 AS Id";
    private const string Quick = "SELECT 1 AS Id";

    // The way the scenario started the pipeline, which decides where its refusal is read.
    private string? _way;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private string Main => "scn-off-" + state.Suffix;

    private string Caller => "scn-off-caller-" + state.Suffix;

    private object Single(string name, string script, bool isEnabled, string overflow = "Refuse") =>
        RunPipelineBodies.Graph(
            name, made.Organization, [RunPipelineBodies.Source("read", script, 1)], ["read"], isEnabled: isEnabled, overflowBehavior: overflow);

    [Given("a pipeline that a person turned off")]
    public async Task OffByAPerson()
    {
        made.Organization = await HostCalls.OrganizationId(state, Cancel).ConfigureAwait(false);
        await RunPipelineCalls.Make(state, made, Main, Single(Main, Quick, true), Cancel).ConfigureAwait(false);
        await RunPipelineCalls.Change(state, Main, Single(Main, Quick, false), Cancel).ConfigureAwait(false);
    }

    // The rule is the host's own: a DisablePipeline policy fired by a PipelineRun evaluation after one failed run.
    [Given("a pipeline that the failure rule turned off")]
    public async Task OffByTheRule()
    {
        made.Organization = await HostCalls.OrganizationId(state, Cancel).ConfigureAwait(false);
        await RunPipelineCalls.Make(state, made, Main, Single(Main, Fails, true), Cancel).ConfigureAwait(false);

        var policy = await state.ExpectAsync(
            HttpMethod.Post, "/policies", new { name = "scn-off-" + state.Suffix, type = "DisablePipeline", configuration = new { } }, [201], Cancel).ConfigureAwait(false);
        Guid policyId;
        using (var created = policy.Json())
        {
            policyId = created.RootElement.GetProperty("id").GetGuid();
        }

        state.Policies.Add(policyId);
        var evaluation = "scn-off-" + state.Suffix;
        await state.ExpectAsync(
            HttpMethod.Post, "/evaluations",
            ScenarioBodies.Evaluation(evaluation, "PipelineRun", new { outcomes = new[] { "Failed" } }, ScenarioBodies.Condition("consecutiveFailures", "GreaterThanOrEqual", 1), policyId),
            [200, 201], Cancel).ConfigureAwait(false);
        state.Evaluations[evaluation] = evaluation;

        var subject = new Subject("Pipeline", Main, await HostCalls.ReadPipelineId(state, Main, Cancel).ConfigureAwait(false));
        await state.ExpectAsync(HttpMethod.Post, $"/evaluations/{evaluation}/subjects/{subject.Kind}/{subject.Id}", new { }, [200, 204], Cancel).ConfigureAwait(false);
        state.Attachments.Add(new Attachment(evaluation, subject));

        await HostCalls.RunToItsEnd(state, Main, Cancel).ConfigureAwait(false);
        await RunPipelineCalls.Until(
            async () =>
            {
                var graph = await state.ExpectAsync(HttpMethod.Get, $"/pipelines/{Main}/graph", null, [200], Cancel).ConfigureAwait(false);
                using var read = graph.Json();
                return !read.RootElement.GetProperty("isEnabled").GetBoolean();
            },
            $"the failure rule did not turn '{Main}' off", Cancel).ConfigureAwait(false);
    }

    [When("the pipeline is turned off")]
    public Task TurnedOffWhileARunWaits()
    {
        var queueing = made.Pipelines[0];
        return RunPipelineCalls.Change(state, queueing, Single(queueing, "WAITFOR DELAY '00:00:30'; SELECT 1 AS Id", false, "Queue"), Cancel);
    }

    [When("a person starts it")]
    public async Task PersonStarts()
    {
        _way = "a person";
        made.Last = await state.SendAsync(HttpMethod.Post, "/etl/trigger/pipeline", ScenarioBodies.Run(Main), Cancel).ConfigureAwait(false);
    }

    [When("a person starts a trial run of it")]
    public async Task TrialStarts()
    {
        var started = await state.ExpectAsync(
            HttpMethod.Post, "/etl/trigger/pipeline",
            new { pipelineName = Main, triggerSource = "Manual", runRoles = ScenarioHost.Roles(ScenarioHost.RunRoleVariable), testRowsPerSource = 1 },
            [200, 202], Cancel).ConfigureAwait(false);
        using var accepted = started.Json();
        made.Execution = accepted.RootElement.GetProperty("executionId").GetGuid();
    }

    [When("a webhook starts it")]
    public async Task WebhookStarts()
    {
        _way = "a webhook";
        made.Webhook = "scn-off-" + state.Suffix;
        var webhook = await state.ExpectAsync(
            HttpMethod.Post, "/webhooks",
            new { name = made.Webhook, pipeline = Main, enabled = true, runRoles = ScenarioHost.Roles(ScenarioHost.RunRoleVariable), parameters = Array.Empty<object>() },
            [201], Cancel).ConfigureAwait(false);
        using var created = webhook.Json();
        made.WebhookSecret = created.RootElement.GetProperty("secret").GetString();
        made.Last = await state.CallWithHeaderAsync($"/etl/webhooks/{made.Webhook}", "X-Webhook-Secret", made.WebhookSecret!, Cancel).ConfigureAwait(false);
    }

    [When("a calling pipeline starts it")]
    public async Task CallerStarts()
    {
        _way = "a calling pipeline";
        await RunPipelineCalls.Make(
            state, made, Caller, RunPipelineBodies.Graph(Caller, made.Organization, [RunPipelineBodies.Child(Main, 1)], []), Cancel).ConfigureAwait(false);
        made.Execution = await HostCalls.Start(state, Caller, Cancel).ConfigureAwait(false);
    }

    [When("a schedule starts it")]
    public async Task ScheduleStarts()
    {
        _way = "a schedule";
        made.Schedule = "scn-off-" + state.Suffix;
        var pipelineId = await HostCalls.ReadPipelineId(state, Main, Cancel).ConfigureAwait(false);
        await state.ExpectAsync(
            HttpMethod.Post, "/schedules",
            new
            {
                name = made.Schedule,
                pipelineId,
                pipelineName = Main,
                schedulerType = "Cron",
                cronExpression = "0 0 3 1 1 ?",
                timeZoneId = "UTC",
                missedFireRule = "Skip",
                isEnabled = true,
                runRoles = ScenarioHost.Roles(ScenarioHost.RunRoleVariable),
            },
            [200, 201], Cancel).ConfigureAwait(false);
        await state.ExpectAsync(HttpMethod.Post, $"/schedules/{made.Schedule}/fire", new { }, [200, 202, 204], Cancel).ConfigureAwait(false);
    }

    [Then("the start is refused because the pipeline is off")]
    public async Task Refused()
    {
        if (string.Equals(_way, "a calling pipeline", StringComparison.Ordinal))
        {
            var run = await HostCalls.WaitForTheEnd(state, Caller, made.Run, Cancel).ConfigureAwait(false);
            run.State.ShouldBe("Failed", $"{run.ResultCode} {run.ResultMessage}");
            run.ResultMessage.ShouldNotBeNull().ShouldContain("is turned off");
            return;
        }

        if (string.Equals(_way, "a schedule", StringComparison.Ordinal))
        {
            await RunPipelineCalls.WaitForARunWith(state, "/etl/executions?take=100", Main, Code, Cancel).ConfigureAwait(false);
            return;
        }

        var answer = made.Last ?? throw new InvalidOperationException("The scenario checks an answer before it asks for one.");
        answer.Status.ShouldBeGreaterThanOrEqualTo(400, answer.Body);
        answer.Body.ShouldContain(Code);
    }

    [Then("the trial run completes")]
    public async Task TrialCompletes()
    {
        var run = await HostCalls.WaitForTheEnd(state, Main, made.Run, Cancel).ConfigureAwait(false);
        run.State.ShouldBe("Completed", $"{run.ResultCode} {run.ResultMessage}");
    }
}
