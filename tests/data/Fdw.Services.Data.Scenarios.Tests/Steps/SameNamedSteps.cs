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
/// The steps of FDW-8945's host proof (SameNamedContainerReads.feature): a data store of two paths that each hold a container of one name, and Compound data sets
/// that join to, or stack, the container of the path each source states. The data set and the store, and their removal, are the data set kind scenarios' (DataSetKindState, DataSetKindHooks).
/// </summary>
[Binding]
internal sealed class SameNamedSteps
{
    private const string Routes = "/api/v1";

    private readonly ScenarioState _state;
    private readonly DataSetKindState _kinds;

    public SameNamedSteps(ScenarioState state, DataSetKindState kinds)
    {
        _state = state;
        _kinds = kinds;
    }

    private string Name => _kinds.Name ?? throw new InvalidOperationException("The scenario reads a data set before it created one.");

    private string StoreName => _kinds.RegionsStore ?? throw new InvalidOperationException("The scenario makes its data set before its data store.");

    [Given("a data store of two paths that each hold a table KindSameRef, the first also holding KindSamePrice")]
    public async Task TwoPathStore()
    {
        var name = $"ScenarioSame{Guid.NewGuid():N}"[..28];
        var read = await _state.SendAsAsync(
            Permission.Write, HttpMethod.Post, $"{Routes}/datastores/get",
            JsonSerializer.Serialize(new { name = ScenarioHost.Required(ScenarioHost.DataStoreVariable) }), CancellationToken.None).ConfigureAwait(false);
        read.Status.ShouldBe(200, read.Body);
        using var first = read.Json();

        var created = await _state.SendAsAsync(
            Permission.Write, HttpMethod.Post, $"{Routes}/datastores", JsonSerializer.Serialize(SameNamedBodies.Store(name, first.RootElement)),
            CancellationToken.None).ConfigureAwait(false);
        created.Status.ShouldBe(201, created.Body);
        _kinds.RegionsStore = name;
    }

    [Given("a Compound data set that joins the prices to the references of the second path")]
    public Task JoinSecond() => MakeJoin(SameNamedBodies.SecondPath);

    [Given("a Compound data set that joins the prices to the references of the first path")]
    public Task JoinFirst() => MakeJoin(ScenarioHost.Required(ScenarioHost.PathVariable));

    [Given("a Compound data set that stacks the references of the first path and the references of the second path")]
    public Task Stack() => Make(
        SameNamedBodies.UnionFields(),
        [
            SameNamedBodies.UnionSource("First", StoreName, ScenarioHost.Required(ScenarioHost.PathVariable), 1),
            SameNamedBodies.UnionSource("Second", StoreName, SameNamedBodies.SecondPath, 2),
        ],
        "Union",
        null);

    [Given("a Compound data set that joins the references of the first path to the references of the second path")]
    public Task JoinRefs() => Make(
        SameNamedBodies.SelfJoinFields(),
        [
            SameNamedBodies.UnionSource("First", StoreName, ScenarioHost.Required(ScenarioHost.PathVariable), 1),
            SameNamedBodies.SecondRefSource("Second", StoreName, SameNamedBodies.SecondPath, 2),
        ],
        "Join",
        SameNamedBodies.RefToRef());

    [When("the person reads the rows of the data set")]
    public async Task Read() => _state.Last = await DataSetKindCalls.Rows(_state, Name, CancellationToken.None).ConfigureAwait(false);

    [Then("reading the data set answers the two prices with the symbols of the first path")]
    public Task FirstSymbols() => Answers(SameNamedBodies.PricesWithFirstSymbols);

    [Then("reading the data set answers the two prices with the symbols of the second path")]
    public Task SecondSymbols() => Answers(SameNamedBodies.PricesWithSecondSymbols);

    [Then("reading the data set answers the references of both paths")]
    public Task BothPaths() => Answers(SameNamedBodies.BothPathsReferences);

    private Task MakeJoin(string referencesPath) => Make(
        SameNamedBodies.JoinFields(),
        [SameNamedBodies.PriceSource(StoreName), SameNamedBodies.RefSource("References", StoreName, referencesPath, 2)],
        "Join",
        SameNamedBodies.PriceToRef());

    // The rows as canonical lines, sorted: the comparison is of the rows, field for field, not of the order.
    private async Task Answers(string[] expected)
    {
        var answer = await DataSetKindCalls.Rows(_state, Name, CancellationToken.None).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
        using var json = answer.Json();
        IReadOnlyList<string> rows = [.. json.RootElement.GetProperty("rows").EnumerateArray().Select(ConvertedRowsBodies.Canonical).Order(StringComparer.Ordinal)];
        rows.ShouldBe([.. expected.Select(ConvertedRowsBodies.Canonical).Order(StringComparer.Ordinal)]);
    }

    private async Task Make(object[] fields, object[] sources, string combination, object[]? joins)
    {
        var name = $"ScenarioSame{Guid.NewGuid():N}"[..28];
        object body = joins is null
            ? new { name, version = "1.0", fields, keyFields = ConvertedRowsBodies.Keys(fields), sources, sourceCombination = combination }
            : new { name, version = "1.0", fields, keyFields = ConvertedRowsBodies.Keys(fields), sources, sourceCombination = combination, joins };
        var answer = await DataSetKindCalls.Create(_state, body, CancellationToken.None).ConfigureAwait(false);
        answer.Status.ShouldBe(201, answer.Body);
        _kinds.Name = name;
    }
}
