using System;
using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>Steps of the scenarios of rights at a save (FDW-11040).</summary>
[Binding]
internal sealed class RightsAtASaveSteps(ScenarioState state, RightsAtASaveState made)
{
    private const string Manager = ScenarioHost.PipelineManagerTokenVariable;
    private const string Writer = ScenarioHost.PipelineWriterTokenVariable;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private Task<Answer> Send(HttpMethod method, string route, object? body, string token = ScenarioHost.TokenVariable) =>
        state.SendAsync(method, route, body, Cancel, token);

    private object Graph(int value) =>
        AbstractPipelineBodies.Graph(made.Made, made.Organization, [RightsAtASaveBodies.Source(value)], []);

    [Given("a pipeline the first person made")]
    public async Task PipelineMade()
    {
        made.Pipeline = "scn-rights-" + state.Suffix;
        made.Organization = await HostCalls.OrganizationId(state, Cancel).ConfigureAwait(false);
        await state.ExpectAsync(HttpMethod.Post, "/pipelines/graph", Graph(1), [201], Cancel).ConfigureAwait(false);
    }

    [Given("a disabled schedule of the first person with a grant on that pipeline")]
    public Task ScheduleWithGrant() =>
        ScheduleMade(null, new { permissions = new[] { "pipelines:execute" }, expiresAt = DateTimeOffset.UtcNow.AddDays(1) });

    [Given("a disabled schedule of the first person with run roles on that pipeline")]
    public Task ScheduleWithRoles() => ScheduleMade(ScenarioHost.Roles(ScenarioHost.RunRoleVariable), null);

    private async Task ScheduleMade(string[]? runRoles, object? runAs)
    {
        made.Schedule = "scn-rights-" + state.Suffix;
        var pipelineId = await HostCalls.ReadPipelineId(state, made.Made, Cancel).ConfigureAwait(false);
        var answer = await state.ExpectAsync(
            HttpMethod.Post, "/schedules", RightsAtASaveBodies.Schedule(made.Schedule, pipelineId, made.Made, runRoles, runAs), [200, 201], Cancel).ConfigureAwait(false);
        using var created = answer.Json();
        made.ScheduleId = created.RootElement.GetProperty("id").GetGuid();
    }

    [Given("a workspace of the first person that owns that pipeline")]
    public async Task WorkspaceThatOwns()
    {
        made.Workspace = "ScnRights" + state.Suffix[..16];
        await state.ExpectAsync(HttpMethod.Post, "/workspaces", new { name = made.Workspace, template = "Data", status = "Active", visibility = "Private", joinPolicy = "Closed" }, [200, 201], Cancel).ConfigureAwait(false);
        var pipelineId = await HostCalls.ReadPipelineId(state, made.Made, Cancel).ConfigureAwait(false);
        await state.ExpectAsync(
            HttpMethod.Post, $"/workspaces/{made.Workspace}/resources",
            new { resourceType = "Pipeline", resourceId = pipelineId, relationship = "Owns" }, [200, 201], Cancel).ConfigureAwait(false);
    }

    [When("the manager changes what the pipeline reads")]
    public async Task ManagerChanges() => made.Last = await Send(HttpMethod.Patch, $"/pipelines/{made.Made}/graph", Graph(2), Manager).ConfigureAwait(false);

    [When("the writer changes what the pipeline reads")]
    public async Task WriterChanges() => made.Last = await Send(HttpMethod.Patch, $"/pipelines/{made.Made}/graph", Graph(2), Writer).ConfigureAwait(false);

    [When("the first person changes what the pipeline reads")]
    public async Task FirstChanges() => made.Last = await Send(HttpMethod.Patch, $"/pipelines/{made.Made}/graph", Graph(2)).ConfigureAwait(false);

    [When("the manager saves the pipeline as it is")]
    public async Task ManagerSavesUnchanged() => made.Last = await Send(HttpMethod.Patch, $"/pipelines/{made.Made}/graph", Graph(1), Manager).ConfigureAwait(false);

    [When("the manager removes the rights of that schedule")]
    public async Task ManagerRemoves() => made.Last = await Remove(Manager).ConfigureAwait(false);

    [When("the writer removes the rights of that schedule")]
    public async Task WriterRemoves() => made.Last = await Remove(Writer).ConfigureAwait(false);

    private Task<Answer> Remove(string token) =>
        Send(HttpMethod.Delete, $"/pipelines/run-rights/Schedule/{made.ScheduleId.ToString("D", CultureInfo.InvariantCulture)}", null, token);

    [When("the first person deletes that workspace")]
    public async Task DeleteWorkspace() => made.Last = await Send(HttpMethod.Delete, $"/workspaces/{made.Workspace}", null).ConfigureAwait(false);

    [Then("the save is answered {int}")]
    public void Answered(int status) => Last.Status.ShouldBe(status, Last.Body);

    [Then("the save is answered {int} with the code {string}")]
    public void AnsweredWith(int status, string code)
    {
        Last.Status.ShouldBe(status, Last.Body);
        Last.Body.ShouldContain(code);
    }

    private Answer Last => made.Last ?? throw new InvalidOperationException("The scenario checks an answer before it asks for one.");
}
