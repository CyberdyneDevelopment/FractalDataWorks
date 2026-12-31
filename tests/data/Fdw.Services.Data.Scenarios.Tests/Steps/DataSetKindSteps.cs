using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

[Binding]
internal sealed class DataSetKindSteps
{
    private readonly ScenarioState _state;
    private readonly DataSetKindState _kinds;

    public DataSetKindSteps(ScenarioState state, DataSetKindState kinds)
    {
        _state = state;
        _kinds = kinds;
    }

    private string Name => _kinds.Name ?? throw new InvalidOperationException("The scenario changes a data set before it created one.");

    private string RegionsStore => _kinds.RegionsStore ?? throw new InvalidOperationException("The scenario adds the regions source before it created its data store.");

    [Given("a second data store over the same connection holds the regions container")]
    public async Task SecondStore()
    {
        var name = $"ScenarioStore{Guid.NewGuid():N}"[..28];
        await DataSetKindCalls.CreateRegionsStore(_state, name, CancellationToken.None).ConfigureAwait(false);
        _kinds.RegionsStore = name;
    }

    [Given("a person who may read and change data sets")]
    public void PersonChangingDataSets() => _state.Person = Permission.Write;

    [Given("a data set of one source over the orders container")]
    public async Task OneSource()
    {
        var name = $"ScenarioKinds{Guid.NewGuid():N}"[..28];
        var answer = await DataSetKindCalls.Create(
            _state,
            new
            {
                name,
                version = "1.0",
                fields = new[] { DataSetKindBodies.OrdersFieldBody() },
                keyFields = new[] { DataSetKindBodies.OrdersKeyBody() },
                sources = new[] { DataSetKindBodies.Orders() },
            },
            CancellationToken.None).ConfigureAwait(false);
        answer.Status.ShouldBe(201, answer.Body);
        _kinds.Name = name;
        _kinds.First = await DataSetKindCalls.Snapshot(_state, name, CancellationToken.None).ConfigureAwait(false);
    }

    [When("the person adds the customers source, joined to the orders source")]
    public Task AddCustomersJoined() => Change(new
    {
        fields = new[] { DataSetKindBodies.OrdersFieldBody(), DataSetKindBodies.CustomersFieldBody() },
        keyFields = new[] { DataSetKindBodies.OrdersKeyBody() },
        sources = new[] { DataSetKindBodies.Orders(), DataSetKindBodies.Customers(DataSetKindBodies.CustomersField) },
        sourceCombination = "Join",
        joins = new[]
        {
            new
            {
                leftSource = DataSetKindBodies.OrdersSource,
                rightSource = "Customers",
                joinType = "Inner",
                columns = new[] { new { leftField = DataSetKindBodies.OrdersField, rightField = DataSetKindBodies.CustomersField } },
            },
        },
    });

    [Given("the data set has gained the customers source, joined to the orders source")]
    public async Task HasCustomersJoined()
    {
        await AddCustomersJoined().ConfigureAwait(false);
        Succeeded();
    }

    [When("the person adds the customers source in a union")]
    public Task AddCustomersUnion() => Change(new
    {
        sources = new[] { DataSetKindBodies.Orders(), DataSetKindBodies.Customers(DataSetKindBodies.OrdersField) },
        sourceCombination = "Union",
    });

    [When("the person adds the regions source in a union")]
    public Task AddRegionsUnion() => Change(new
    {
        sources = new[] { DataSetKindBodies.Orders(), DataSetKindBodies.Regions(RegionsStore) },
        sourceCombination = "Union",
    });

    [When("the person adds the regions source in a union with the {string} strategy")]
    public Task AddRegionsUnionWithStrategy(string strategy) => Change(new
    {
        sources = new[] { DataSetKindBodies.Orders(), DataSetKindBodies.Regions(RegionsStore) },
        sourceCombination = "Union",
        federationStrategy = strategy,
    });

    [Given("the data set has gained the regions source in a union with the {string} strategy")]
    public async Task HasRegionsWithStrategy(string strategy)
    {
        await AddRegionsUnionWithStrategy(strategy).ConfigureAwait(false);
        Succeeded();
    }

    [When("the person leaves only the orders source and removes nothing else")]
    public Task OnlyOrders() => Change(new { sources = new[] { DataSetKindBodies.Orders() } });

    [When("the person leaves only the orders source and removes the joined field, the joins and the combination")]
    public Task OnlyOrdersRemovingTheJoin() => Change(new
    {
        fields = new[] { DataSetKindBodies.OrdersFieldBody() },
        keyFields = new[] { DataSetKindBodies.OrdersKeyBody() },
        sources = new[] { DataSetKindBodies.Orders() },
        joins = Array.Empty<object>(),
        sourceCombination = string.Empty,
    });

    [When("the person leaves only the orders source and removes the combination")]
    public Task OnlyOrdersRemovingTheCombination() => Change(new
    {
        sources = new[] { DataSetKindBodies.Orders() },
        sourceCombination = string.Empty,
    });

    [When("the person leaves only the orders source and removes the combination and the strategy")]
    public Task OnlyOrdersRemovingTheCombinationAndStrategy() => Change(new
    {
        sources = new[] { DataSetKindBodies.Orders() },
        sourceCombination = string.Empty,
        federationStrategy = string.Empty,
        federationOptions = Array.Empty<object>(),
    });

    [Then("the data set is a {string} data set")]
    public async Task IsOfKind(string kind)
    {
        using var detail = await DataSetKindCalls.Read(_state, Name, CancellationToken.None).ConfigureAwait(false);
        detail.RootElement.GetProperty("implementation").GetString().ShouldBe(kind);
    }

    [Then("the data set states no federation strategy")]
    public async Task StatesNoStrategy()
    {
        using var detail = await DataSetKindCalls.Read(_state, Name, CancellationToken.None).ConfigureAwait(false);
        var stated = detail.RootElement.TryGetProperty("federationStrategy", out var strategy) && strategy.ValueKind != JsonValueKind.Null;
        stated.ShouldBeFalse(detail.RootElement.ToString());
    }

    [Then("the data set keeps its identity, its first field and its first source")]
    public async Task Keeps()
    {
        var now = await DataSetKindCalls.Snapshot(_state, Name, CancellationToken.None).ConfigureAwait(false);
        var first = _kinds.Created;

        now.Id.ShouldBe(first.Id);
        now.FieldId.ShouldBe(first.FieldId);
        now.SourceId.ShouldBe(first.SourceId);
        now.MappingIds.ShouldBe(first.MappingIds);
        now.FieldVersions.ShouldBeGreaterThanOrEqualTo(first.FieldVersions);
    }

    [Then("reading the data set answers {int} rows")]
    public async Task ReadsRows(int rows)
    {
        var answer = await DataSetKindCalls.Rows(_state, Name, CancellationToken.None).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
        using var json = answer.Json();
        json.RootElement.GetProperty("rows").GetArrayLength().ShouldBe(rows, answer.Body);
    }

    // A Federated data set does not page in the store (FederatedDataSetType: its sources are combined in memory, FDW-876, FDW-884), so the row
    // route refuses a page of it (DataSetReadGate.Readable); the scenario records that answer rather than rows the host does not give.
    [When("the person reads the data set a page at a time")]
    public async Task ReadsAPage() => _state.Last = await DataSetKindCalls.Rows(_state, Name, CancellationToken.None).ConfigureAwait(false);

    // The answer's texts are read as JSON strings, since the body escapes the quotes a message holds.
    [Then("the answer lists {string}")]
    public void Lists(string text)
    {
        using var json = _state.Answered.Json();
        Texts(json.RootElement).Any(value => value.Contains(text, StringComparison.Ordinal)).ShouldBeTrue(_state.Answered.Body);
    }

    private static IEnumerable<string> Texts(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.String)
            return [element.GetString()!];
        if (element.ValueKind == JsonValueKind.Object)
            return element.EnumerateObject().SelectMany(property => Texts(property.Value));
        return element.ValueKind == JsonValueKind.Array ? element.EnumerateArray().SelectMany(Texts) : [];
    }

    private async Task Change(object body) => _state.Last = await DataSetKindCalls.Patch(_state, Name, body, CancellationToken.None).ConfigureAwait(false);

    private void Succeeded() => _state.Answered.Status.ShouldBe(200, _state.Answered.Body);
}
