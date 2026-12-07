using System;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>
/// The steps of OwningWorkspace.feature (FDW-9475): a data store, a calculation and a data view made with a stated owning workspace, the resources route and the owners
/// route that answer it, and a writer who may not add to the workspace refused. What they make is the promotion scenarios' (PromotionState), so PromotionHooks removes it.
/// Both workspace routes are list routes: each answers the page it declares (<c>PaginatedResponse</c>), so the steps read its <c>items</c>.
/// </summary>
[Binding]
internal sealed class OwningWorkspaceSteps
{
    private const string Routes = "/api/v1";

    private readonly ScenarioState _state;
    private readonly PromotionState _promotion;
    private string? _refusedName;
    private Sent[]? _together;

    public OwningWorkspaceSteps(ScenarioState state, PromotionState promotion)
    {
        _state = state;
        _promotion = promotion;
    }

    [Given("a data store made with the source workspace as its owning workspace")]
    public async Task StoreMadeInSource()
    {
        var name = $"ScenarioOwned{Guid.NewGuid():N}"[..28];
        var created = await MakeStore(Permission.Promote, name).ConfigureAwait(false);
        created.Status.ShouldBe(201, created.Body);
        var read = await ReadStore(name).ConfigureAwait(false);
        read.Status.ShouldBe(200, read.Body);
        using var json = read.Json();
        _promotion.Store = new PromotionState.Made("DataStore", name, json.RootElement.GetProperty("id").GetGuid());
    }

    [Then("the resources of the source workspace list the data store as Owns")]
    public async Task ListedAsOwns()
    {
        var store = Store();
        var answer = await Resources(string.Empty).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
        using var json = answer.Json();
        var row = json.RootElement.GetProperty("items").EnumerateArray().SingleOrDefault(r => r.GetProperty("resourceId").GetGuid() == store.Id);
        row.ValueKind.ShouldBe(JsonValueKind.Object, $"The source workspace's resources do not list data store {store.Name}: {answer.Body}");
        row.GetProperty("resourceType").GetString().ShouldBe("DataStore");
        row.GetProperty("relationship").GetString().ShouldBe("Owns");
    }

    [Then("the resources of the source workspace narrowed to Uses do not list the data store")]
    public async Task NotListedAsUses()
    {
        var store = Store();
        var answer = await Resources("?relationship=Uses").ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
        using var json = answer.Json();
        json.RootElement.GetProperty("items").EnumerateArray().ShouldNotContain(r => r.GetProperty("resourceId").GetGuid() == store.Id);
    }

    [Given("a calculation made with the source workspace as its owning workspace")]
    public async Task CalculationMadeInSource()
    {
        var name = $"ScenarioOwned{Guid.NewGuid():N}"[..28];
        var body = JsonSerializer.SerializeToNode(DomainListBodies.Calculation(name, null))!.AsObject();
        body["owningWorkspace"] = _promotion.SourceMade.Name;
        var created = await _state.SendAsAsync(Permission.Promote, HttpMethod.Post, $"{Routes}/calculation-entities", body.ToJsonString(), CancellationToken.None)
            .ConfigureAwait(false);
        created.Status.ShouldBe(201, created.Body);
        using var json = created.Json();
        _promotion.Calculation = new PromotionState.Made("Calculation", name, json.RootElement.GetProperty("id").GetGuid());
    }

    // The view shows a data set the person makes first, in no stated workspace: only the view states one.
    [Given("a data view made with the source workspace as its owning workspace")]
    public async Task ViewMadeInSource()
    {
        var subject = $"ScenarioSubject{Guid.NewGuid():N}"[..28];
        var dataSet = new
        {
            name = subject,
            version = "1.0",
            fields = new[] { new { name = DataSetKindBodies.OrdersField, dataType = "Int32", isNullable = false, isFilterable = true } },
            sources = new[] { DataSetKindBodies.Orders() },
        };
        var made = await _state.SendAsAsync(Permission.Promote, HttpMethod.Post, $"{Routes}/datasets", JsonSerializer.Serialize(dataSet), CancellationToken.None)
            .ConfigureAwait(false);
        made.Status.ShouldBe(201, made.Body);
        var read = await _state.SendAsAsync(Permission.Promote, HttpMethod.Get, $"{Routes}/datasets/{subject}", null, CancellationToken.None).ConfigureAwait(false);
        read.Status.ShouldBe(200, read.Body);
        using var readJson = read.Json();
        _promotion.DataSet = new PromotionState.Made("DataSet", subject, readJson.RootElement.GetProperty("id").GetGuid());

        var name = $"scenario-owned-{Guid.NewGuid():N}"[..28];
        var view = JsonSerializer.Serialize(new { name, subjectDataSetId = _promotion.DataSet.Id.ToString("D"), owningWorkspace = _promotion.SourceMade.Name });
        var created = await _state.SendAsAsync(Permission.Promote, HttpMethod.Post, $"{Routes}/data-views", view, CancellationToken.None).ConfigureAwait(false);
        created.Status.ShouldBe(201, created.Body);
        using var json = created.Json();
        _promotion.View = new PromotionState.Made("DataView", name, json.RootElement.GetProperty("id").GetGuid());
    }

    [Given("a data set for data views to show and {int} data sets in the default workspace to delete")]
    public async Task SubjectAndSetsToDelete(int count)
    {
        _promotion.DataSet = await MakeDataSet($"ScenarioSubject{Guid.NewGuid():N}"[..28]).ConfigureAwait(false);
        for (var made = 0; made < count; made++)
            _promotion.ToDelete.Add(await MakeDataSet($"ScenarioDelete{Guid.NewGuid():N}"[..28]).ConfigureAwait(false));
    }

    // Each request is timed on its own, so one that waited on another until the command timeout shows as late even if it then answered.
    [When("the person sends {int} data view creates stating the source workspace and the {int} data set deletes at once")]
    public async Task CreatesAndDeletesTogether(int creates, int deletes)
    {
        _promotion.ToDelete.Count.ShouldBe(deletes);
        var subject = _promotion.DataSet ?? throw new InvalidOperationException("The scenario makes data views before it made the data set they show.");
        var views = Enumerable.Range(0, creates).Select(_ => $"scenario-together-{Guid.NewGuid():N}"[..28]).ToList();
        var sent = views
            .Select(name => Timed(true, name, () => _state.SendAsAsync(
                Permission.Promote, HttpMethod.Post, $"{Routes}/data-views",
                JsonSerializer.Serialize(new { name, subjectDataSetId = subject.Id.ToString("D"), owningWorkspace = _promotion.SourceMade.Name }), CancellationToken.None)))
            .Concat(_promotion.ToDelete.Select(set => Timed(false, set.Name, () => _state.SendAsAsync(
                Permission.Promote, HttpMethod.Delete, $"{Routes}/datasets/{set.Name}", null, CancellationToken.None))))
            .ToList();
        _together = await Task.WhenAll(sent).ConfigureAwait(false);

        foreach (var created in _together.Where(t => t.Create && t.Answer.Status == 201))
        {
            using var json = created.Answer.Json();
            _promotion.Views.Add(new PromotionState.Made("DataView", created.Name, json.RootElement.GetProperty("id").GetGuid()));
        }

        _promotion.ToDelete.RemoveAll(set => _together.Any(t => !t.Create && string.Equals(t.Name, set.Name, StringComparison.Ordinal) && t.Answer.Status is 200 or 204));
    }

    [Then("every create is answered 201 and every delete 200 or 204, each before the {int} second command timeout")]
    public void AllFinishedInTime(int seconds)
    {
        var together = _together ?? throw new InvalidOperationException("The scenario checks the answers before it sent the requests.");
        var report = string.Join("; ", together.Select(t => $"{(t.Create ? "create" : "delete")} {t.Name}: {t.Answer.Status} in {t.Elapsed.TotalSeconds:F1}s {t.Answer.Body}"));
        together.ShouldAllBe(t => t.Create ? t.Answer.Status == 201 : t.Answer.Status == 200 || t.Answer.Status == 204, report);
        together.ShouldAllBe(t => t.Elapsed < TimeSpan.FromSeconds(seconds), report);
    }

    [Then(@"^the owners of the (data store|calculation|data view) are the source workspace only$")]
    public async Task OwnedBySourceOnly(string thing)
    {
        var made = thing switch
        {
            "data store" => Store(),
            "calculation" => _promotion.Calculation ?? throw new InvalidOperationException("The scenario reads the calculation's owners before it made one."),
            _ => _promotion.View ?? throw new InvalidOperationException("The scenario reads the data view's owners before it made one."),
        };
        var answer = await _state.SendAsAsync(
            Permission.Promote, HttpMethod.Get, $"{Routes}/workspaces/resources/{made.Kind}/{made.Id:D}/owners", null, CancellationToken.None).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
        using var json = answer.Json();

        // The default placement did not run: the stated workspace is the one owner, not one of two.
        var owner = json.RootElement.GetProperty("items").EnumerateArray().ShouldHaveSingleItem();
        owner.GetProperty("workspaceId").GetGuid().ShouldBe(_promotion.SourceMade.Id);
        owner.GetProperty("workspaceName").GetString().ShouldBe(_promotion.SourceMade.Name);
    }

    [When("the writer makes a data store stating the source workspace as its owning workspace")]
    public async Task WriterMakesStore()
    {
        _refusedName = $"ScenarioRefused{Guid.NewGuid():N}"[..28];
        _state.Last = await MakeStore(Permission.Write, _refusedName).ConfigureAwait(false);
        if (_state.Last.Status == 201)
            _promotion.Store = new PromotionState.Made("DataStore", _refusedName, Guid.Empty);
    }

    // The workspace is private and closed and the writer is no member: it may not see it, so the refusal is WorkspaceNotVisible (404), or, where it may see and not
    // change it, the policy's write refusal (403). Either refuses; a 201 is the fault this scenario is for.
    [Then("the create is refused as one the writer may not make there")]
    public void Refused()
    {
        var answer = _state.Last ?? throw new InvalidOperationException("The scenario checks the refusal before it sent the create.");
        answer.Status.ShouldBeOneOf([403, 404], answer.Body);
    }

    [Then("no data store of that name is read")]
    public async Task NothingMade()
    {
        var answer = await ReadStore(_refusedName ?? throw new InvalidOperationException("The scenario checks the store before it tried to make one.")).ConfigureAwait(false);
        answer.Status.ShouldBe(404, answer.Body);
    }

    // The writer holds no workspace permission, so it may change a workspace only by its standing in it (WriteWorkspaceQuestion: workspaces:write
    // would let it write every workspace, the source too). The promotion person makes a discoverable workspace that admits whoever asks as a
    // Contributor, a role that writes; the writer asks, is admitted, and may change that workspace. It is no member of the source, which is private
    // and closed, so it may not change the source.
    [When("a person who holds no workspace permission and is no member of the source workspace joins a workspace as a Contributor and attaches the data store as owned to it")]
    public async Task OutsiderTakesStore()
    {
        var store = Store();
        var name = $"ScenarioForeign{Guid.NewGuid():N}"[..28];
        var made = await _state.SendAsAsync(
            Permission.Promote, HttpMethod.Post, $"{Routes}/workspaces",
            JsonSerializer.Serialize(new
            {
                name, implementation = "DataWorkspace", status = "Active", visibility = "Discoverable", joinPolicy = "AutoApprove", autoApproveRole = "Contributor",
            }), CancellationToken.None)
            .ConfigureAwait(false);
        made.Status.ShouldBeOneOf([200, 201], made.Body);
        using var detail = made.Json();
        _promotion.Foreign = new PromotionState.Workspace(name, detail.RootElement.GetProperty("id").GetGuid());

        var joined = await _state.SendAsAsync(
            Permission.Write, HttpMethod.Post, $"{Routes}/workspaces/{name}/membership-requests",
            JsonSerializer.Serialize(new { requestedRole = "Contributor", justification = "The owning-workspace scenario's outsider" }), CancellationToken.None)
            .ConfigureAwait(false);
        joined.Status.ShouldBeOneOf([200, 201], joined.Body);

        _state.Last = await _state.SendAsAsync(
            Permission.Write, HttpMethod.Post, $"{Routes}/workspaces/{name}/resources",
            JsonSerializer.Serialize(new { resourceType = store.Kind, resourceId = store.Id, relationship = "Owns" }), CancellationToken.None).ConfigureAwait(false);
    }

    [When("the person lists the resources of the source workspace narrowed to Holds")]
    public async Task ListUnknownRelationship() => _state.Last = await Resources("?relationship=Holds").ConfigureAwait(false);

    private static async Task<Sent> Timed(bool create, string name, Func<Task<Answer>> send)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var answer = await send().ConfigureAwait(false);
        return new Sent(create, name, answer, clock.Elapsed);
    }

    // A data set over the orders container, in no stated workspace: the default placement owns it in the person's default workspace, so its delete retires that link.
    private async Task<PromotionState.Made> MakeDataSet(string name)
    {
        var dataSet = new
        {
            name,
            version = "1.0",
            fields = new[] { new { name = DataSetKindBodies.OrdersField, dataType = "Int32", isNullable = false, isFilterable = true } },
            sources = new[] { DataSetKindBodies.Orders() },
        };
        var made = await _state.SendAsAsync(Permission.Promote, HttpMethod.Post, $"{Routes}/datasets", JsonSerializer.Serialize(dataSet), CancellationToken.None)
            .ConfigureAwait(false);
        made.Status.ShouldBe(201, made.Body);
        var read = await _state.SendAsAsync(Permission.Promote, HttpMethod.Get, $"{Routes}/datasets/{name}", null, CancellationToken.None).ConfigureAwait(false);
        read.Status.ShouldBe(200, read.Body);
        using var json = read.Json();
        return new PromotionState.Made("DataSet", name, json.RootElement.GetProperty("id").GetGuid());
    }

    private PromotionState.Made Store() => _promotion.Store ?? throw new InvalidOperationException("The scenario reads the data store before it made one.");

    private Task<Answer> Resources(string query) => _state.SendAsAsync(
        Permission.Promote, HttpMethod.Get, $"{Routes}/workspaces/{_promotion.SourceMade.Name}/resources{query}", null, CancellationToken.None);

    // The store body the promotion scenarios send (a store over the scenario connection's path with the KindRegions container), with the owning workspace stated.
    private async Task<Answer> MakeStore(Permission person, string name)
    {
        var first = await ReadStore(ScenarioHost.Required(ScenarioHost.DataStoreVariable)).ConfigureAwait(false);
        first.Status.ShouldBe(200, first.Body);
        using var firstJson = first.Json();
        var body = JsonSerializer.SerializeToNode(DataSetKindBodies.RegionsStore(name, firstJson.RootElement))!.AsObject();
        body["owningWorkspace"] = _promotion.SourceMade.Name;
        return await _state.SendAsAsync(person, HttpMethod.Post, $"{Routes}/datastores", body.ToJsonString(), CancellationToken.None).ConfigureAwait(false);
    }

    private Task<Answer> ReadStore(string name) => _state.SendAsAsync(
        Permission.Promote, HttpMethod.Post, $"{Routes}/datastores/get", JsonSerializer.Serialize(new { name }), CancellationToken.None);

    private sealed record Sent(bool Create, string Name, Answer Answer, TimeSpan Elapsed);
}
