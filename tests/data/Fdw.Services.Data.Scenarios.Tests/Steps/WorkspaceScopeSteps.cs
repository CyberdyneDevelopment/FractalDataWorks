using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>The steps of WorkspaceScope.feature (FDW-10412): the lists narrowed to one workspace, and a connection attached to a workspace.</summary>
[Binding]
internal sealed class WorkspaceScopeSteps
{
    private const string Routes = "/api/v1/workspaces";
    private const string Kinds = "(data set|connection|pipeline)";
    private const string Resource = "Connection";

    private readonly ScenarioState _state;
    private readonly ScopedThingState _scoped;
    private readonly List<string> _made = [];
    private string? _shared;
    private string? _closed;

    public WorkspaceScopeSteps(ScenarioState state, ScopedThingState scoped)
    {
        _state = state;
        _scoped = scoped;
    }

    private string Shared => _shared ?? throw new InvalidOperationException("The scenario asks for its workspace before it made one.");

    private string Closed => _closed ?? throw new InvalidOperationException("The scenario asks for its closed workspace before it made one.");

    // The connections' person makes the workspace and so may change it. Anyone else joins it as a Contributor, who may.
    [Given($"^a workspace the person of a {Kinds} may change$")]
    public async Task SharedWorkspace(string kind)
    {
        _shared = await Make(new { visibility = "Discoverable", joinPolicy = "AutoApprove", autoApproveRole = "Contributor" }).ConfigureAwait(false);
        var person = ScopedKind.Of(kind).Person;
        if (person == Permission.Configure)
            return;

        var joined = await _state.SendAsAsync(
            person, HttpMethod.Post, $"{Routes}/{_shared}/membership-requests",
            JsonSerializer.Serialize(new { requestedRole = "Contributor", justification = "The workspace scope scenario" }), CancellationToken.None).ConfigureAwait(false);
        joined.Status.ShouldBeOneOf([200, 201], joined.Body);
    }

    [Given("^a closed workspace of another person$")]
    public async Task ClosedWorkspace() => _closed = await Make(new { visibility = "Private", joinPolicy = "Closed" }).ConfigureAwait(false);

    [Given($"^a {Kinds} of the scenario in the workspace$")]
    public async Task MadeInWorkspace(string kind)
    {
        var name = $"ScenarioScoped{Guid.NewGuid():N}"[..30];
        if (string.Equals(kind, "connection", StringComparison.Ordinal))
        {
            _scoped.Made = await ScopedThingCalls.Make(_state, ScopedKind.Of(kind), name, null, CancellationToken.None).ConfigureAwait(false);
            await Attached().ConfigureAwait(false);
            return;
        }

        _scoped.Made = await ScopedThingCalls.MakeOwned(_state, ScopedKind.Of(kind), name, Shared, CancellationToken.None).ConfigureAwait(false);
    }

    [When("^the connection is attached to the workspace$")]
    public async Task Attached()
    {
        var answer = await _state.SendAsAsync(
            Permission.Configure, HttpMethod.Post, $"{Routes}/{Shared}/resources",
            JsonSerializer.Serialize(new { resourceType = Resource, resourceId = _scoped.Thing.Id, relationship = "Uses" }), CancellationToken.None).ConfigureAwait(false);
        answer.Status.ShouldBeOneOf([200, 201], answer.Body);
    }

    [When("^the connection is detached from the workspace$")]
    public async Task Detached()
    {
        var (attachment, _) = (await Attachments().ConfigureAwait(false)).ShouldHaveSingleItem();
        var answer = await _state.SendAsAsync(Permission.Configure, HttpMethod.Delete, $"{Routes}/{Shared}/resources/{attachment:D}", null, CancellationToken.None)
            .ConfigureAwait(false);
        answer.Status.ShouldBeOneOf([200, 204], answer.Body);
    }

    [When("^the connection is deleted$")]
    public async Task Deleted()
    {
        await ScopedThingCalls.Remove(_state, _scoped.Thing, CancellationToken.None).ConfigureAwait(false);
        _scoped.Made = null;
    }

    [When($"^the list of the {Kinds} kind is asked for a workspace that is not there$")]
    public async Task ListedForNothing(string kind) => await ListedFor(kind, "scenario-no-such-workspace").ConfigureAwait(false);

    [When($"^the list of the {Kinds} kind is asked for the closed workspace$")]
    public async Task ListedForClosed(string kind) => await ListedFor(kind, Closed).ConfigureAwait(false);

    [Then($"^the list of the workspace (holds|does not hold) the {Kinds}$")]
    public async Task WorkspaceListHolds(string holds, string kind) =>
        await Listed(kind, new(StringComparer.Ordinal) { ["workspace"] = Shared }, holds).ConfigureAwait(false);

    [Then($"^the list of the workspace and the app \"([^\"]*)\" (holds|does not hold) the {Kinds}$")]
    public async Task WorkspaceAndAppListHolds(string app, string holds, string kind) =>
        await Listed(kind, new(StringComparer.Ordinal) { ["workspace"] = Shared, ["app"] = app }, holds).ConfigureAwait(false);

    [Then("^the workspace holds the connection under its own name$")]
    public async Task HoldsUnderName() => (await Attachments().ConfigureAwait(false)).ShouldHaveSingleItem().Name.ShouldBe(_scoped.Thing.Name);

    [Then("^the workspace holds no connection$")]
    public async Task HoldsNone() => (await Attachments().ConfigureAwait(false)).ShouldBeEmpty();

    // After the thing's own hook: a workspace goes once nothing of the scenario is in it.
    [AfterScenario(Order = 20000)]
    public async Task RemoveWorkspaces()
    {
        var failures = new List<Exception>();
        foreach (var workspace in _made)
        {
            try
            {
                var answer = await _state.SendAsAsync(Permission.Configure, HttpMethod.Delete, $"{Routes}/{workspace}", null, CancellationToken.None).ConfigureAwait(false);
                answer.Status.ShouldBeOneOf([200, 204], answer.Body);
            }
            catch (Exception exception)
            {
                failures.Add(exception);
            }
        }

        if (failures.Count > 0)
            throw new AggregateException("The workspace scope scenario could not remove every workspace it made.", failures);
    }

    private async Task<string> Make(object admits)
    {
        var name = $"ScenarioWsScope{Guid.NewGuid():N}"[..30];
        var body = JsonSerializer.SerializeToNode(admits)!.AsObject();
        body["name"] = name;
        body["implementation"] = "DataWorkspace";
        body["status"] = "Active";
        var made = await _state.SendAsAsync(Permission.Configure, HttpMethod.Post, Routes, body.ToJsonString(), CancellationToken.None).ConfigureAwait(false);
        made.Status.ShouldBeOneOf([200, 201], made.Body);
        _made.Add(name);
        return name;
    }

    private async Task ListedFor(string kind, string workspace) =>
        _state.Last = await ScopedThingCalls.List(
            _state, ScopedKind.Of(kind), new Dictionary<string, string>(StringComparer.Ordinal) { ["workspace"] = workspace }, CancellationToken.None).ConfigureAwait(false);

    private Task Listed(string kind, Dictionary<string, string> selections, string holds)
    {
        _scoped.Thing.Kind.Word.ShouldBe(kind);
        return ScopedThingCalls.ShouldList(_state, _scoped.Thing, selections, string.Equals(holds, "holds", StringComparison.Ordinal), CancellationToken.None);
    }

    // The workspace is the scenario's own, so every connection in it is the scenario's.
    private async Task<List<(Guid Id, string? Name)>> Attachments()
    {
        var answer = await _state.SendAsAsync(Permission.Configure, HttpMethod.Get, $"{Routes}/{Shared}/resources", null, CancellationToken.None).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
        using var json = answer.Json();
        return
        [
            .. json.RootElement.GetProperty("items").EnumerateArray()
                .Where(item => string.Equals(item.GetProperty("resourceType").GetString(), Resource, StringComparison.Ordinal))
                .Select(item => (item.GetProperty("id").GetGuid(), item.GetProperty("name").GetString())),
        ];
    }
}
