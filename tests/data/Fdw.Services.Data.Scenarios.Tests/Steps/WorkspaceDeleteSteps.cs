using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>
/// The steps of WorkspaceDeletes.feature (FDW-9475, scn5): workspace creates and deletes of one person sent together for several rounds, each timed, and then every deleted
/// workspace looked for through the routes. Its permissions are found by the stored name (<c>GET /permissions?q=workspaces/{id}</c>, the lists person, who holds
/// <c>settings/role:read</c>); the workspace by a word only its description carries (<c>GET /workspaces?q=</c>) and by its name (<c>GET /workspaces/{Name}</c>).
/// What the scenario made and did not delete is removed after it.
/// </summary>
[Binding]
internal sealed class WorkspaceDeleteSteps
{
    private const string Routes = "/api/v1";

    private readonly ScenarioState _state;
    private readonly List<Made> _live = [];
    private readonly List<Made> _deleted = [];
    private readonly List<Sent> _sent = [];

    public WorkspaceDeleteSteps(ScenarioState state)
    {
        _state = state;
    }

    // Each is checked before it is deleted, so an absence afterwards is one the delete made: found by its word (the description search reaches its own description) and
    // holding its two permissions.
    [Given("{int} workspaces to delete, each described by a word of its own, each found by that word and with its view and query permissions listed")]
    public async Task WorkspacesToDelete(int count)
    {
        for (var made = 0; made < count; made++)
        {
            var workspace = Named();
            var created = await Create(workspace).ConfigureAwait(false);
            created.Status.ShouldBe(201, created.Body);
            var live = workspace with { Id = IdOf(created) };
            _live.Add(live);
            await IsLive(live).ConfigureAwait(false);
        }
    }

    // Each request is timed on its own, so one that waited on another until the command timeout shows as late even if it then answered.
    [When("the person sends {int} workspace creates and the {int} workspace deletes at once, for {int} rounds, each round deleting the workspaces the round before made")]
    public async Task CreatesAndDeletesTogether(int creates, int deletes, int rounds)
    {
        for (var round = 1; round <= rounds; round++)
        {
            var toDelete = _live.ToList();
            toDelete.Count.ShouldBe(deletes, $"Round {round} has {toDelete.Count} workspaces to delete: a create of the round before was not answered 201.");
            if (round > 1)
            {
                foreach (var workspace in toDelete)
                    await IsLive(workspace).ConfigureAwait(false);
            }

            var made = Enumerable.Range(0, creates).Select(_ => Named()).ToList();
            var answers = await Task.WhenAll(
                made.Select(workspace => Timed(round, true, workspace, () => Create(workspace)))
                    .Concat(toDelete.Select(workspace => Timed(round, false, workspace, () => _state.SendAsAsync(
                        Permission.Promote, HttpMethod.Delete, $"{Routes}/workspaces/{workspace.Name}", null, CancellationToken.None)))))
                .ConfigureAwait(false);
            _sent.AddRange(answers);

            foreach (var answer in answers.Where(a => !a.Create && a.Answer.Status is 200 or 204))
            {
                _live.Remove(answer.Workspace);
                _deleted.Add(answer.Workspace);
            }

            foreach (var answer in answers.Where(a => a.Create && a.Answer.Status == 201))
                _live.Add(answer.Workspace with { Id = IdOf(answer.Answer) });

            // A round whose answers are not all as expected ends the rounds: the Then step reports every answer sent.
            if (answers.Any(a => a.Create ? a.Answer.Status != 201 : a.Answer.Status is not (200 or 204)))
                return;
        }
    }

    [Then("every workspace create was answered 201 and every workspace delete 200 or 204, each before the {int} second command timeout")]
    public void AllFinishedInTime(int seconds)
    {
        _sent.ShouldNotBeEmpty("The scenario checks the answers before it sent the requests.");
        var report = string.Join("; ", _sent.Select(s =>
            $"round {s.Round} {(s.Create ? "create" : "delete")} {s.Workspace.Name}: {s.Answer.Status} in {s.Elapsed.TotalSeconds:F1}s {s.Answer.Body}"));
        _sent.ShouldAllBe(s => s.Create ? s.Answer.Status == 201 : s.Answer.Status == 200 || s.Answer.Status == 204, report);
        _sent.ShouldAllBe(s => s.Elapsed < TimeSpan.FromSeconds(seconds), report);
    }

    [Then("no deleted workspace is read, found by its description word, or has a view or query permission listed")]
    public async Task NothingLiveLeft()
    {
        _deleted.ShouldNotBeEmpty("The scenario looks for what deleted workspaces left before it deleted any.");
        foreach (var workspace in _deleted)
        {
            var read = await _state.SendAsAsync(Permission.Promote, HttpMethod.Get, $"{Routes}/workspaces/{workspace.Name}", null, CancellationToken.None).ConfigureAwait(false);
            read.Status.ShouldBe(404, $"Deleted workspace {workspace.Name} is still read: {read.Body}");
            (await FoundByWord(workspace).ConfigureAwait(false)).ShouldBeFalse($"Deleted workspace {workspace.Name} is still found by its description word {workspace.Word}.");
            (await Permissions(workspace).ConfigureAwait(false)).ShouldBeEmpty($"Deleted workspace {workspace.Name} ({workspace.Id:D}) left permissions behind.");
        }
    }

    [AfterScenario]
    public async Task RemoveWhatIsLeft()
    {
        var failures = new List<Exception>();
        foreach (var workspace in _live)
        {
            try
            {
                var answer = await _state.SendAsAsync(Permission.Promote, HttpMethod.Delete, $"{Routes}/workspaces/{workspace.Name}", null, CancellationToken.None)
                    .ConfigureAwait(false);
                answer.Status.ShouldBeOneOf([200, 204], answer.Body);
            }
            catch (Exception exception)
            {
                failures.Add(exception);
            }
        }

        if (failures.Count > 0)
            throw new AggregateException("The workspace delete scenario could not remove every workspace it made.", failures);
    }

    private static Made Named()
    {
        var mark = Guid.NewGuid().ToString("N");
        return new Made($"ScenarioWsDel{mark}"[..28], $"wsdelword{mark}"[..24], Guid.Empty);
    }

    private static Guid IdOf(Answer answer)
    {
        using var json = answer.Json();
        return json.RootElement.GetProperty("id").GetGuid();
    }

    private static async Task<Sent> Timed(int round, bool create, Made workspace, Func<Task<Answer>> send)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var answer = await send().ConfigureAwait(false);
        return new Sent(round, create, workspace, answer, clock.Elapsed);
    }

    private Task<Answer> Create(Made workspace) => _state.SendAsAsync(
        Permission.Promote, HttpMethod.Post, $"{Routes}/workspaces",
        JsonSerializer.Serialize(new
        {
            name = workspace.Name, implementation = "DataWorkspace", status = "Active", visibility = "Private", joinPolicy = "Closed",
            description = $"A workspace the delete race scenario makes, marked {workspace.Word}",
        }),
        CancellationToken.None);

    private async Task IsLive(Made workspace)
    {
        (await FoundByWord(workspace).ConfigureAwait(false)).ShouldBeTrue(
            $"Workspace {workspace.Name} is not found by the word {workspace.Word} its description carries: the description search must reach a workspace's own description (DescriptionSearchReach Own or Everything).");
        (await Permissions(workspace).ConfigureAwait(false)).Count.ShouldBe(2, $"Workspace {workspace.Name} ({workspace.Id:D}) does not list its view and query permissions.");
    }

    private async Task<bool> FoundByWord(Made workspace)
    {
        var found = await _state.SendAsAsync(
            Permission.Promote, HttpMethod.Get, $"{Routes}/workspaces?q={Uri.EscapeDataString(workspace.Word)}&match=contains", null, CancellationToken.None).ConfigureAwait(false);
        found.Status.ShouldBe(200, found.Body);
        using var json = found.Json();
        return json.RootElement.GetProperty("items").EnumerateArray()
            .Any(item => string.Equals(item.GetProperty("name").GetString(), workspace.Name, StringComparison.Ordinal));
    }

    // The permissions whose stored name carries the workspace's id: workspaces/{id}:view and :query. A name can be shown with the tenant's organization prefix, so the
    // end of the name is compared.
    private async Task<List<string>> Permissions(Made workspace)
    {
        var resource = $"workspaces/{workspace.Id:D}";
        var listed = await _state.SendAsAsync(
            Permission.Lists, HttpMethod.Get, $"{Routes}/permissions?q={Uri.EscapeDataString(resource)}&match=contains", null, CancellationToken.None).ConfigureAwait(false);
        listed.Status.ShouldBe(200, listed.Body);
        using var json = listed.Json();
        return
        [
            .. json.RootElement.GetProperty("items").EnumerateArray()
                .Select(item => item.GetProperty("name").GetString() ?? string.Empty)
                .Where(name => name.EndsWith($"{resource}:view", StringComparison.Ordinal) || name.EndsWith($"{resource}:query", StringComparison.Ordinal)),
        ];
    }

    private sealed record Made(string Name, string Word, Guid Id);

    private sealed record Sent(int Round, bool Create, Made Workspace, Answer Answer, TimeSpan Elapsed);
}
