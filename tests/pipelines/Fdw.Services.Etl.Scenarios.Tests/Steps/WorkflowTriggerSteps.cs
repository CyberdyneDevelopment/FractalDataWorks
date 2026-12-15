using System;
using System.Diagnostics;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>Steps of the workflow trigger scenario (FDW-9167): the route asks the permission a run-starting person holds, and the run it made reads back.</summary>
[Binding]
internal sealed class WorkflowTriggerSteps(ScenarioState state, WorkflowTriggerState trigger)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Given("a person who may start runs")]
    public static void PersonStartingRuns() => _ = ScenarioHost.Required(ScenarioHost.TokenVariable);

    [When("the person starts a workflow of a made-up name through its route")]
    public async Task StartWorkflow()
    {
        trigger.Name = $"scn-workflow-{Guid.NewGuid():N}";
        trigger.Last = await state.SendAsync(
            HttpMethod.Post, $"/workflows/{trigger.Name}/execute", new { correlationId = Guid.NewGuid().ToString("D"), triggerSource = "Manual" }, Cancel,
            addressVariable: ScenarioHost.EtlAddressVariable).ConfigureAwait(false);
    }

    [Then("the workflow route answers status {int} with the code {string}")]
    public void AnswersWithCode(int status, string code)
    {
        trigger.Answered.Status.ShouldBe(status, trigger.Answered.Body);
        trigger.Answered.Body.ShouldContain(code, Case.Sensitive, trigger.Answered.Body);
    }

    [Then("the run it recorded reads back with a state")]
    public async Task RecordReadsBack()
    {
        using var accepted = trigger.Answered.Json();
        var execution = accepted.RootElement.GetProperty("executionId").GetGuid();
        execution.ShouldNotBe(Guid.Empty, trigger.Answered.Body);

        // The record can be read a moment after the route answers: a 404 is waited through, as the pipeline runs' scenarios do.
        var waited = Stopwatch.StartNew();
        Answer? last = null;
        while (waited.Elapsed < ScenarioHost.Seconds(ScenarioHost.WaitVariable))
        {
            last = await state.ExpectAsync(HttpMethod.Get, $"/etl/executions/{execution}", null, [200, 404], Cancel).ConfigureAwait(false);
            if (last.Status == 200)
            {
                using var record = last.Json();
                record.RootElement.GetProperty("state").GetString().ShouldNotBeNullOrWhiteSpace(last.Body);
                return;
            }

            await Task.Delay(ScenarioHost.Seconds(ScenarioHost.PollVariable), Cancel).ConfigureAwait(false);
        }

        throw new InvalidOperationException($"The run {execution} the workflow route recorded was not readable at /etl/executions/{execution} within the wait; the last answer was {last?.Status}: {last?.Body}");
    }
}
