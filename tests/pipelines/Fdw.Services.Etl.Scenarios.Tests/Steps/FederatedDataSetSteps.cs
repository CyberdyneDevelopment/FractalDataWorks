using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Reqnroll;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>
/// The steps of FDW-8481's host proof that the file join's do not already have: a second data store over the same fixture, and a data set whose two
/// sources are in the two stores and states no federation strategy.
/// </summary>
[Binding]
internal sealed class FederatedDataSetSteps(ScenarioState state, FileJoinState files)
{
    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Given("a second file data store over the file join fixture")]
    public async Task GivenASecondStore()
    {
        var name = "scn-files2-" + state.Suffix;
        _ = await state.ExpectAsync(HttpMethod.Post, "/datastores", FileJoinBodies.Store(name), [201], Cancel).ConfigureAwait(false);
        files.SecondDataStore = name;
    }

    [Given("a data set that unions the orders' regions of the first store with the region codes of the second, stating no strategy")]
    public async Task GivenAUnionAcrossStores()
    {
        var name = "scn-federated-" + state.Suffix;
        var first = files.DataStore ?? throw new InvalidOperationException("The scenario makes its data set before its first data store.");
        var second = files.SecondDataStore ?? throw new InvalidOperationException("The scenario makes its data set before its second data store.");
        _ = await state.ExpectAsync(HttpMethod.Post, "/datasets", FileJoinBodies.UnionAcrossStores(name, first, second), [201], Cancel).ConfigureAwait(false);
        files.DataSet = name;
    }

    [Then("the data set states no federation strategy")]
    public async Task ThenItStatesNoStrategy()
    {
        var dataSet = files.DataSet ?? throw new InvalidOperationException("The scenario reads its data set before it made one.");
        var answer = await state.ExpectAsync(HttpMethod.Get, $"/datasets/{dataSet}", null, [200], Cancel).ConfigureAwait(false);
        using var json = answer.Json();
        (json.RootElement.TryGetProperty("federationStrategy", out var strategy) && strategy.ValueKind != JsonValueKind.Null).ShouldBeFalse(answer.Body);
    }
}
