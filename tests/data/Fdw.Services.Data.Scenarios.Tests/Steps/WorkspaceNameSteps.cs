using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>The steps of WorkspaceNames.feature (FDW-10677). The workspaces are removed here, each by its id.</summary>
[Binding]
internal sealed class WorkspaceNameSteps
{
    private const string Routes = "/api/v1/workspaces";
    private const string Changed = "Changed by its id";

    private readonly ScenarioState _state;
    private readonly string _name = $"ScenarioName{Guid.NewGuid():N}"[..28];
    private readonly List<(Permission Person, Guid Id)> _made = [];
    private Guid _shared;
    private Guid _own;
    private string _sharedBefore = string.Empty;

    public WorkspaceNameSteps(ScenarioState state) => _state = state;

    [Given("a workspace of the global tenant")]
    public async Task MakeShared()
    {
        _shared = await Made(Permission.Secrets).ConfigureAwait(false);
        _sharedBefore = await ReadShared().ConfigureAwait(false);
    }

    [Given("a tenant administrator makes a workspace with the same name")]
    public async Task MakeOwn() => _own = await Made(Permission.TenantAdministrator).ConfigureAwait(false);

    [When("the tenant administrator makes another workspace with the same name")]
    public async Task MakeAgain()
    {
        _state.Last = await Make(Permission.TenantAdministrator).ConfigureAwait(false);
        Keep(Permission.TenantAdministrator, _state.Last);
    }

    [When("the tenant administrator opens the workspace by its name")]
    public async Task OpenByName() => _state.Last = await Send(Permission.TenantAdministrator, HttpMethod.Get, _name, null).ConfigureAwait(false);

    [When("the tenant administrator opens their own workspace by its id")]
    public async Task OpenById() => _state.Last = await Send(Permission.TenantAdministrator, HttpMethod.Get, Text(_own), null).ConfigureAwait(false);

    [When("the tenant administrator changes the purpose of their own workspace by its id")]
    public async Task ChangeById() =>
        _state.Last = await Send(Permission.TenantAdministrator, HttpMethod.Patch, Text(_own), JsonSerializer.Serialize(new { purpose = Changed })).ConfigureAwait(false);

    [Then("the answer shows the id of each of the two workspaces")]
    public void ShowsBoth()
    {
        _state.Answered.Body.ShouldContain(Text(_shared));
        _state.Answered.Body.ShouldContain(Text(_own));
    }

    [Then("the answer is the tenant's own workspace, under its name")]
    public void IsOwn()
    {
        using var json = _state.Answered.Json();
        json.RootElement.GetProperty("id").GetGuid().ShouldBe(_own, _state.Answered.Body);
        json.RootElement.GetProperty("name").GetString().ShouldBe(_name);
    }

    [Then("the workspace of the global tenant is unchanged")]
    public async Task SharedUnchanged() => (await ReadShared().ConfigureAwait(false)).ShouldBe(_sharedBefore);

    [AfterScenario]
    public async Task RemoveTheWorkspaces()
    {
        // Each is asked before any is judged, so a refusal of one does not leave another behind.
        List<Answer> answers = [];
        foreach (var (person, id) in _made)
            answers.Add(await Send(person, HttpMethod.Delete, Text(id), null).ConfigureAwait(false));

        foreach (var answer in answers)
            answer.Status.ShouldBeOneOf([200, 204], answer.Body);
    }

    private static string Text(Guid id) => id.ToString("D");

    private async Task<Guid> Made(Permission person)
    {
        var answer = await Make(person).ConfigureAwait(false);
        answer.Status.ShouldBeOneOf([200, 201], answer.Body);
        return Keep(person, answer);
    }

    // Records a workspace that was made, for its removal.
    private Guid Keep(Permission person, Answer answer)
    {
        if (answer.Status is not (200 or 201)) return Guid.Empty;

        using var json = answer.Json();
        var id = json.RootElement.GetProperty("id").GetGuid();
        _made.Add((person, id));
        return id;
    }

    private async Task<string> ReadShared()
    {
        var answer = await Send(Permission.Secrets, HttpMethod.Get, Text(_shared), null).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
        return answer.Body;
    }

    private Task<Answer> Make(Permission person) => _state.SendAsAsync(
        person, HttpMethod.Post, Routes,
        JsonSerializer.Serialize(new { name = _name, template = "Data", status = "Active", visibility = "Private", joinPolicy = "Closed" }), CancellationToken.None);

    private Task<Answer> Send(Permission person, HttpMethod method, string workspace, string? json) =>
        _state.SendAsAsync(person, method, $"{Routes}/{workspace}", json, CancellationToken.None);
}
