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
/// The steps of FDW-8516's host proof (ConvertedDataSetRows.feature): a data set is read, converted to a Graph data set and read again, and the rows are the same.
/// The data set, its second data store and their removal are the data set kind scenarios' (DataSetKindState, DataSetKindHooks).
/// </summary>
[Binding]
internal sealed class ConvertedRowsSteps
{
    private const string Routes = "/api/v1";

    private readonly ScenarioState _state;
    private readonly DataSetKindState _kinds;
    private readonly ConvertedRowsState _rows;

    public ConvertedRowsSteps(ScenarioState state, DataSetKindState kinds, ConvertedRowsState rows)
    {
        _state = state;
        _kinds = kinds;
        _rows = rows;
    }

    private string Name => _kinds.Name ?? throw new InvalidOperationException("The scenario reads a data set before it created one.");

    [Given("a Simple data set whose fields LId, LK1, LK2 and LV read the columns Id, K1, K2 and LV of the left table")]
    public Task Simple() => Make(ConvertedRowsBodies.LeftFields(), [ConvertedRowsBodies.LeftSource()], null, []);

    [Given("a Simple data set whose fields LId, LK1, LK2 and LV read the columns Id, K1, K2 and LV of the left table, keeping the rows whose LK2 is not \"a\" and LK1 is not 4")]
    public Task SimpleFiltered() => Make(ConvertedRowsBodies.LeftFields(), [ConvertedRowsBodies.LeftSource()], null, [], ConvertedRowsBodies.NotANorFour());

    [Given("a Compound data set that joins the left table to the right table on K1 and K2")]
    public Task Compound() => Make(
        [.. ConvertedRowsBodies.LeftFields(), .. ConvertedRowsBodies.RightFields()],
        [ConvertedRowsBodies.LeftSource(), ConvertedRowsBodies.RightSource(ScenarioHost.Required(ScenarioHost.DataStoreVariable))],
        "Join",
        ConvertedRowsBodies.Joins("Inner", ("LK1", "RK1"), ("LK2", "RK2")));

    [Given("a second data store over the same connection holds the right table")]
    public async Task SecondStore()
    {
        var name = $"ScenarioStore{Guid.NewGuid():N}"[..28];
        var read = await _state.SendAsAsync(
            Permission.Write, HttpMethod.Post, $"{Routes}/datastores/get",
            JsonSerializer.Serialize(new { name = ScenarioHost.Required(ScenarioHost.DataStoreVariable) }), CancellationToken.None).ConfigureAwait(false);
        read.Status.ShouldBe(200, read.Body);
        using var first = read.Json();

        var created = await _state.SendAsAsync(
            Permission.Write, HttpMethod.Post, $"{Routes}/datastores", JsonSerializer.Serialize(ConvertedRowsBodies.RightStore(name, first.RootElement)),
            CancellationToken.None).ConfigureAwait(false);
        created.Status.ShouldBe(201, created.Body);
        _kinds.RegionsStore = name;
    }

    [Given("a Federated data set that joins the left table to the right table on K1 and K2")]
    public Task Federated() => Make(
        [.. ConvertedRowsBodies.LeftFields(), .. ConvertedRowsBodies.RightFields()],
        [ConvertedRowsBodies.LeftSource(), ConvertedRowsBodies.RightSource(RightStoreName())],
        "Join",
        ConvertedRowsBodies.Joins("Inner", ("LK1", "RK1"), ("LK2", "RK2")));

    [Given("a Federated data set that joins the left table to the right table by a Full join on the one field K1 that both sides map")]
    public Task FederatedFullShared() => Make(
        ConvertedRowsBodies.SharedFields(),
        [ConvertedRowsBodies.SharedLeft(), ConvertedRowsBodies.SharedRight(RightStoreName())],
        "Join",
        ConvertedRowsBodies.Joins("Full", ("K1", "K1")));

    [Given("a Federated data set that unions the left table and the right table into the fields Id, K1, K2 and V")]
    public Task FederatedUnion() => Make(
        ConvertedRowsBodies.UnionFields(),
        [ConvertedRowsBodies.UnionLeft(), ConvertedRowsBodies.UnionRight(RightStoreName())],
        "Union",
        []);

    [Given("a Graph data set made by hand over the left table whose field LId is fed by the output field Id")]
    public async Task HandMade()
    {
        var name = $"ScenarioConvert{Guid.NewGuid():N}"[..28];
        var created = await _state.SendAsAsync(
            Permission.Write, HttpMethod.Post, $"{Routes}/datasets/graph", JsonSerializer.Serialize(ConvertedRowsBodies.HandMadeGraph(name)), CancellationToken.None).ConfigureAwait(false);
        created.Status.ShouldBe(201, created.Body);
        _kinds.Name = name;
    }

    [Given("the rows of the data set are read")]
    public async Task ReadBefore() => _rows.Before = await ReadRows().ConfigureAwait(false);

    [When("the person converts the data set to a Graph data set")]
    public async Task Convert() => _state.Last = await _state.SendAsAsync(
        Permission.Write, HttpMethod.Patch, $"{Routes}/datasets/{Name}/convert", JsonSerializer.Serialize(new { batchSize = 500 }), CancellationToken.None).ConfigureAwait(false);

    [Then("reading the data set answers the rows it answered before")]
    public async Task SameRows()
    {
        var before = _rows.Before ?? throw new InvalidOperationException("The scenario compares the rows before it read them.");
        (await ReadRows().ConfigureAwait(false)).ShouldBe(before);
    }

    [Then("reading the data set answers the five rows of the left table under the names LId, LK1, LK2 and LV")]
    public Task LeftRows() => Answers(ConvertedRowsBodies.LeftRows);

    [Then("reading the data set answers only the second row of the left table")]
    public Task SecondLeftRow() => Answers([ConvertedRowsBodies.LeftRows[1]]);

    [Then("reading the data set answers the two joined rows with the fields of both sides")]
    public Task JoinedRows() => Answers(ConvertedRowsBodies.JoinedRows);

    [Then("reading the data set answers the ten rows of both tables under the names Id, K1, K2 and V")]
    public Task UnionedRows() => Answers(ConvertedRowsBodies.UnionedRows);

    [Then("reading the data set answers the five rows of the left table under the names LId and LV")]
    public Task HandMadeRows() => Answers(ConvertedRowsBodies.HandMadeRows);

    private string RightStoreName() => _kinds.RegionsStore ?? throw new InvalidOperationException("The scenario makes its data set before its second data store.");

    // The rows as canonical lines, sorted: a converted data set is not read in its key order, and the comparison is of the rows, field for field.
    private async Task<IReadOnlyList<string>> ReadRows()
    {
        var answer = await DataSetKindCalls.Rows(_state, Name, CancellationToken.None).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
        using var json = answer.Json();
        return [.. json.RootElement.GetProperty("rows").EnumerateArray().Select(ConvertedRowsBodies.Canonical).Order(StringComparer.Ordinal)];
    }

    private async Task Answers(string[] expected) =>
        (await ReadRows().ConfigureAwait(false)).ShouldBe([.. expected.Select(ConvertedRowsBodies.Canonical).Order(StringComparer.Ordinal)]);

    private async Task Make(object[] fields, object[] sources, string? combination, object[] joins, params object[] filters)
    {
        var name = $"ScenarioConvert{Guid.NewGuid():N}"[..28];
        // A union states no joins (the data set kind scenarios send none), a join states its pairs.
        object body = combination switch
        {
            null => new { name, version = "1.0", fields, keyFields = ConvertedRowsBodies.Keys(fields), sources, filters },
            "Union" => new { name, version = "1.0", fields, keyFields = ConvertedRowsBodies.Keys(fields), sources, sourceCombination = combination, filters },
            _ => new { name, version = "1.0", fields, keyFields = ConvertedRowsBodies.Keys(fields), sources, sourceCombination = combination, joins, filters },
        };
        var answer = await DataSetKindCalls.Create(_state, body, CancellationToken.None).ConfigureAwait(false);
        answer.Status.ShouldBe(201, answer.Body);
        _kinds.Name = name;
    }
}
