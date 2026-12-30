using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>The steps of DataSetOwnerChange.feature (FDW-11065, FDW-11068).</summary>
[Binding]
internal sealed class DataSetOwnerChangeSteps
{
    private const string Routes = "/api/v1";

    private readonly ScenarioState _state;
    private readonly List<string> _workspaces = [];
    private string? _dataSet;
    private string? _joined;
    private Guid _joinedId;

    public DataSetOwnerChangeSteps(ScenarioState state) => _state = state;

    private string DataSet => _dataSet ?? throw new InvalidOperationException("The scenario asks for its data set before it made one.");

    private string Joined => _joined ?? throw new InvalidOperationException("The scenario asks for its joined workspace before it made one.");

    [Given("a data set over the orders container, owned by a workspace the writer is no member of")]
    public async Task OwnedDataSet()
    {
        var (_, ownerId) = await MakeWorkspace(new { visibility = "Private", joinPolicy = "Closed" }).ConfigureAwait(false);
        var name = $"ScenarioOwner{Guid.NewGuid():N}"[..28];
        var made = await _state.SendAsAsync(
            Permission.Configure, HttpMethod.Post, $"{Routes}/datasets",
            JsonSerializer.Serialize(new
            {
                name,
                version = "1.0",
                owner = new { kind = "Workspace", id = ownerId },
                fields = new[] { DataSetKindBodies.OrdersFieldBody() },
                keyFields = new[] { DataSetKindBodies.OrdersKeyBody() },
                sources = new[] { DataSetKindBodies.Orders() },
            }),
            CancellationToken.None).ConfigureAwait(false);
        made.Status.ShouldBe(201, made.Body);
        _dataSet = name;
    }

    [Given("a workspace the writer and a person with no platform permission have joined as Contributors")]
    public async Task JoinedWorkspace()
    {
        (_joined, _joinedId) = await MakeWorkspace(new { visibility = "Discoverable", joinPolicy = "AutoApprove", autoApproveRole = "Contributor" }).ConfigureAwait(false);
        foreach (var person in new[] { Permission.Write, Permission.None })
        {
            var joined = await _state.SendAsAsync(
                person, HttpMethod.Post, $"{Routes}/workspaces/{Joined}/membership-requests",
                JsonSerializer.Serialize(new { requestedRole = "Contributor", justification = "The data set owner scenario" }), CancellationToken.None).ConfigureAwait(false);
            joined.Status.ShouldBeOneOf([200, 201], joined.Body);
        }
    }

    [Given("a data set over the orders container, owned by the joined workspace")]
    public async Task DataSetOfTheJoinedWorkspace()
    {
        var name = $"ScenarioOwner{Guid.NewGuid():N}"[..28];
        var made = await _state.SendAsAsync(
            Permission.Configure, HttpMethod.Post, $"{Routes}/datasets",
            JsonSerializer.Serialize(new
            {
                name,
                version = "1.0",
                owner = new { kind = "Workspace", id = _joinedId },
                fields = new[] { DataSetKindBodies.OrdersFieldBody() },
                keyFields = new[] { DataSetKindBodies.OrdersKeyBody() },
                sources = new[] { DataSetKindBodies.Orders() },
            }),
            CancellationToken.None).ConfigureAwait(false);
        made.Status.ShouldBe(201, made.Body);
        _dataSet = name;
    }

    [Given("the person with no platform permission reads the data set through the joined workspace")]
    public async Task ReadsRows()
    {
        var answer = await ReadThroughTheJoinedWorkspace().ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
    }

    [When("the person who made the joined workspace gives the data set to the scenario organization")]
    public async Task GiveToTheOrganization()
    {
        var organization = await DomainListCalls.OrganizationId(_state, CancellationToken.None).ConfigureAwait(false);
        var given = await _state.SendAsAsync(
            Permission.Configure, HttpMethod.Patch, $"{Routes}/datasets/{DataSet}",
            JsonSerializer.Serialize(new { owner = new { kind = "Organization", id = organization } }), CancellationToken.None).ConfigureAwait(false);
        given.Status.ShouldBeOneOf([200, 204], given.Body);
    }

    [When("the person who made the joined workspace gives the data set to an organization that is not there")]
    public async Task GiveToNoOrganization() =>
        _state.Last = await _state.SendAsAsync(
            Permission.Configure, HttpMethod.Patch, $"{Routes}/datasets/{DataSet}",
            JsonSerializer.Serialize(new { owner = new { kind = "Organization", id = Guid.NewGuid() } }), CancellationToken.None).ConfigureAwait(false);

    [Then("the person with no platform permission still reads the data set through the joined workspace")]
    public Task StillReadsRows() => ReadsRows();

    [When("the writer makes the joined workspace the owner of the data set")]
    public async Task GiveAway() =>
        _state.Last = await _state.SendAsAsync(
            Permission.Write, HttpMethod.Patch, $"{Routes}/datasets/{DataSet}",
            JsonSerializer.Serialize(new { owner = new { kind = "Workspace", id = _joinedId } }), CancellationToken.None).ConfigureAwait(false);

    [Then("the person with no platform permission reads no rows of the data set through the joined workspace")]
    public async Task ReadsNothing()
    {
        var answer = await ReadThroughTheJoinedWorkspace().ConfigureAwait(false);
        answer.Status.ShouldBe(404, answer.Body);
    }

    private Task<Answer> ReadThroughTheJoinedWorkspace() => _state.SendAsAsync(
        Permission.None, HttpMethod.Post, $"{Routes}/{Joined}/{DataSet}", JsonSerializer.Serialize(new { skip = 0, take = 50 }), CancellationToken.None);

    // The data set goes first: the workspaces go once nothing of the scenario is in them.
    [AfterScenario("FDW-11065")]
    public async Task Remove()
    {
        if (_dataSet is { } dataSet)
        {
            var removed = await _state.SendAsAsync(Permission.Configure, HttpMethod.Delete, $"{Routes}/datasets/{dataSet}", null, CancellationToken.None).ConfigureAwait(false);
            removed.Status.ShouldBeOneOf([200, 204], removed.Body);
        }

        foreach (var workspace in _workspaces)
        {
            var removed = await _state.SendAsAsync(Permission.Configure, HttpMethod.Delete, $"{Routes}/workspaces/{workspace}", null, CancellationToken.None).ConfigureAwait(false);
            removed.Status.ShouldBeOneOf([200, 204], removed.Body);
        }
    }

    private async Task<(string Name, Guid Id)> MakeWorkspace(object admits)
    {
        var name = $"ScenarioWsOwner{Guid.NewGuid():N}"[..30];
        var body = JsonSerializer.SerializeToNode(admits)!.AsObject();
        body["name"] = name;
        body["template"] = "Data";
        body["status"] = "Active";
        var made = await _state.SendAsAsync(Permission.Configure, HttpMethod.Post, $"{Routes}/workspaces", body.ToJsonString(), CancellationToken.None).ConfigureAwait(false);
        made.Status.ShouldBeOneOf([200, 201], made.Body);
        _workspaces.Add(name);

        var read = await _state.SendAsAsync(Permission.Configure, HttpMethod.Get, $"{Routes}/workspaces/{name}", null, CancellationToken.None).ConfigureAwait(false);
        read.Status.ShouldBe(200, read.Body);
        using var json = read.Json();
        return (name, json.RootElement.GetProperty("id").GetGuid());
    }
}
