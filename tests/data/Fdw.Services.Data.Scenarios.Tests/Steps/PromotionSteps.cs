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
/// The steps of the host proof of the data set and data store movers (PromotedDataSetAndStore.feature, FDW-8982, FDW-9165): two workspaces, a data set or a data store
/// the source owns, the promotion between them, and what the host then answers. Every call is the promotion person's (Permission.Promote).
/// </summary>
[Binding]
internal sealed class PromotionSteps
{
    private const string Routes = "/api/v1";

    private readonly ScenarioState _state;
    private readonly PromotionState _promotion;

    public PromotionSteps(ScenarioState state, PromotionState promotion)
    {
        _state = state;
        _promotion = promotion;
    }

    [Given("a person who may promote items")]
    public void Person() => _state.Person = Permission.Promote;

    // A promotion comes from a workspace that holds development work and goes into one that accepts promotions, two settings
    // of a workspace; the host refuses any other pair (PromotionKindNotAllowed).
    [Given("a Data development workspace as the source and a Data workspace as the target")]
    public async Task TwoWorkspaces()
    {
        _promotion.Source = await MakeWorkspace(holdsDevelopmentWork: true).ConfigureAwait(false);
        _promotion.Target = await MakeWorkspace(holdsDevelopmentWork: false).ConfigureAwait(false);
    }

    [Given("a data set owned by the source workspace over the orders container")]
    public async Task DataSetOwnedBySource()
    {
        var name = $"ScenarioPromo{Guid.NewGuid():N}"[..28];
        var created = await _state.SendAsAsync(
            Permission.Promote, HttpMethod.Post, $"{Routes}/datasets",
            JsonSerializer.Serialize(new
            {
                name,
                version = "1.0",
                owner = new { kind = "Workspace", id = _promotion.SourceMade.Id },
                fields = new[] { DataSetKindBodies.OrdersFieldBody() },
                keyFields = new[] { DataSetKindBodies.OrdersKeyBody() },
                sources = new[] { DataSetKindBodies.Orders() },
            }),
            CancellationToken.None).ConfigureAwait(false);
        created.Status.ShouldBe(201, created.Body);
        using var detail = created.Json();
        _promotion.DataSet = new PromotionState.Made("DataSet", name, detail.RootElement.GetProperty("id").GetGuid());
    }

    [Given("the rows of the data set to be promoted are read")]
    public async Task ReadBefore() => _promotion.RowsBefore = await ReadRows().ConfigureAwait(false);

    [Given("a data store the source workspace owns")]
    public async Task DataStoreOwnedBySource()
    {
        var name = $"ScenarioStore{Guid.NewGuid():N}"[..28];
        var first = await ReadStore(ScenarioHost.Required(ScenarioHost.DataStoreVariable)).ConfigureAwait(false);
        using var firstJson = first.Json();
        var created = await _state.SendAsAsync(
            Permission.Promote, HttpMethod.Post, $"{Routes}/datastores", JsonSerializer.Serialize(DataSetKindBodies.RegionsStore(name, firstJson.RootElement)),
            CancellationToken.None).ConfigureAwait(false);
        created.Status.ShouldBe(201, created.Body);
        var read = await ReadStore(name).ConfigureAwait(false);
        read.Status.ShouldBe(200, read.Body);
        using var readJson = read.Json();
        var made = new PromotionState.Made("DataStore", name, readJson.RootElement.GetProperty("id").GetGuid());
        _promotion.Store = made;

        // The data store has no owner field on its create route: the workspace owns it through the Owns link the attach route writes.
        var attached = await _state.SendAsAsync(
            Permission.Promote, HttpMethod.Post, $"{Routes}/workspaces/{_promotion.SourceMade.Name}/resources",
            JsonSerializer.Serialize(new { resourceType = made.Kind, resourceId = made.Id, relationship = "Owns" }), CancellationToken.None).ConfigureAwait(false);
        attached.Status.ShouldBeOneOf([200, 201], attached.Body);

        // The store was placed in the person's default workspace when it was made; attached as owned, it moved, so the source is its one owner and the promotion can claim it
        // (FDW-9475, scn4: it held two owning rows and the promotion refused with Workspaces-41004).
        var owners = await _state.SendAsAsync(
            Permission.Promote, HttpMethod.Get, $"{Routes}/workspaces/resources/{made.Kind}/{made.Id:D}/owners", null, CancellationToken.None).ConfigureAwait(false);
        owners.Status.ShouldBe(200, owners.Body);
        using var ownersJson = owners.Json();
        ownersJson.RootElement.GetProperty("items").EnumerateArray().ShouldHaveSingleItem().GetProperty("workspaceId").GetGuid().ShouldBe(_promotion.SourceMade.Id, owners.Body);
    }

    [When("the person promotes the data set from the source into the target")]
    public Task PromoteDataSet() => Promote(_promotion.DataSet ?? throw new InvalidOperationException("The scenario promotes a data set before it made one."));

    [When("the person promotes the data store from the source into the target")]
    public Task PromoteDataStore() => Promote(_promotion.Store ?? throw new InvalidOperationException("The scenario promotes a data store before it made one."));

    [Then("reading the promoted data set answers the rows it answered before")]
    public async Task SameRows()
    {
        var before = _promotion.RowsBefore ?? throw new InvalidOperationException("The scenario compares the rows before it read them.");
        (await ReadRows().ConfigureAwait(false)).ShouldBe(before);
    }

    [Then("the data store is still read by its name")]
    public async Task StoreRead()
    {
        var answer = await ReadStore(_promotion.Store?.Name ?? throw new InvalidOperationException("The scenario reads the data store before it made one.")).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
    }

    [Then("the data set is listed as arrived in the target and as left from the source")]
    public Task DataSetListed() => Listed(_promotion.Moved ?? throw new InvalidOperationException("The scenario checks the lists before it promoted."));

    [Then("the data store is listed as arrived in the target and as left from the source")]
    public Task StoreListed() => Listed(_promotion.Moved ?? throw new InvalidOperationException("The scenario checks the lists before it promoted."));

    private async Task<PromotionState.Workspace> MakeWorkspace(bool holdsDevelopmentWork)
    {
        var name = $"ScenarioPromo{Guid.NewGuid():N}"[..28];
        var created = await _state.SendAsAsync(
            Permission.Promote, HttpMethod.Post, $"{Routes}/workspaces",
            JsonSerializer.Serialize(new { name, template = "Data", holdsDevelopmentWork, acceptsPromotions = !holdsDevelopmentWork, status = "Active", visibility = "Private", joinPolicy = "Closed" }), CancellationToken.None).ConfigureAwait(false);
        created.Status.ShouldBeOneOf([200, 201], created.Body);
        using var detail = created.Json();
        return new PromotionState.Workspace(name, detail.RootElement.GetProperty("id").GetGuid());
    }

    private Task<Answer> ReadStore(string name) => _state.SendAsAsync(
        Permission.Promote, HttpMethod.Post, $"{Routes}/datastores/get", JsonSerializer.Serialize(new { name }), CancellationToken.None);

    private async Task Promote(PromotionState.Made item)
    {
        _state.Last = await _state.SendAsAsync(
            Permission.Promote, HttpMethod.Post, $"{Routes}/workspaces/{_promotion.SourceMade.Name}/promotions",
            JsonSerializer.Serialize(new { target = _promotion.TargetMade.Name, items = new[] { new { kind = item.Kind, id = item.Id } } }), CancellationToken.None).ConfigureAwait(false);
        _promotion.Moved = item;
    }

    private async Task Listed(PromotionState.Made item)
    {
        (await Promotions(_promotion.TargetMade.Name, "arrived", item.Id).ConfigureAwait(false)).ShouldBeTrue($"The target's promotions list shows no {item.Kind} {item.Name} that arrived.");
        (await Promotions(_promotion.SourceMade.Name, "left", item.Id).ConfigureAwait(false)).ShouldBeTrue($"The source's promotions list shows no {item.Kind} {item.Name} that left.");
    }

    private async Task<bool> Promotions(string workspace, string list, Guid resourceId)
    {
        var answer = await _state.SendAsAsync(Permission.Promote, HttpMethod.Get, $"{Routes}/workspaces/{workspace}/promotions", null, CancellationToken.None).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
        using var json = answer.Json();
        return json.RootElement.GetProperty(list).EnumerateArray().Any(entry => entry.GetProperty("resourceId").GetGuid() == resourceId);
    }

    // The rows as canonical lines, sorted, so the comparison is of the rows and not of the order a page came in.
    private async Task<IReadOnlyList<string>> ReadRows()
    {
        var name = _promotion.DataSet?.Name ?? throw new InvalidOperationException("The scenario reads the data set before it made one.");
        var answer = await _state.SendAsAsync(
            Permission.Promote, HttpMethod.Post, $"{Routes}/data/{name}", JsonSerializer.Serialize(new { skip = 0, take = 50 }), CancellationToken.None).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
        using var json = answer.Json();
        return [.. json.RootElement.GetProperty("rows").EnumerateArray().Select(ConvertedRowsBodies.Canonical).Order(StringComparer.Ordinal)];
    }
}
