using System;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>The calls to the data set routes that the data set kind steps and their after-scenario hook share.</summary>
internal static class DataSetKindCalls
{
    private const string Routes = "/api/v1";

    internal static Task<Answer> Create(ScenarioState state, object body, CancellationToken cancellationToken) =>
        state.SendAsync(HttpMethod.Post, $"{Routes}/datasets", JsonSerializer.Serialize(body), cancellationToken);

    internal static Task<Answer> Patch(ScenarioState state, string name, object body, CancellationToken cancellationToken) =>
        state.SendAsync(HttpMethod.Patch, $"{Routes}/datasets/{name}", JsonSerializer.Serialize(body), cancellationToken);

    internal static Task<Answer> Rows(ScenarioState state, string name, CancellationToken cancellationToken) =>
        state.SendAsAsync(Permission.Write, HttpMethod.Post, $"{Routes}/data/{name}", JsonSerializer.Serialize(new { skip = 0, take = 50 }), cancellationToken);

    internal static async Task<JsonDocument> Read(ScenarioState state, string name, CancellationToken cancellationToken)
    {
        var answer = await state.SendAsAsync(Permission.Write, HttpMethod.Get, $"{Routes}/datasets/{name}", null, cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
        return answer.Json();
    }

    internal static async Task<DataSetKindState.DataSetSnapshot> Snapshot(ScenarioState state, string name, CancellationToken cancellationToken)
    {
        using var detail = await Read(state, name, cancellationToken).ConfigureAwait(false);
        var field = detail.RootElement.GetProperty("fields").EnumerateArray()
            .Single(item => string.Equals(item.GetProperty("name").GetString(), DataSetKindBodies.OrdersField, StringComparison.Ordinal));
        var source = detail.RootElement.GetProperty("sources").EnumerateArray()
            .Single(item => string.Equals(item.GetProperty("sourceName").GetString(), DataSetKindBodies.OrdersSource, StringComparison.Ordinal));

        var history = await state.SendAsAsync(
            Permission.Write, HttpMethod.Get, $"{Routes}/datasets/{name}/fields/{DataSetKindBodies.OrdersField}/history", null, cancellationToken).ConfigureAwait(false);
        history.Status.ShouldBe(200, history.Body);
        using var versions = history.Json();

        return new DataSetKindState.DataSetSnapshot(
            detail.RootElement.GetProperty("id").GetString()!,
            field.GetProperty("id").GetString()!,
            source.GetProperty("id").GetString()!,
            [.. source.GetProperty("fieldMappings").EnumerateArray().Select(mapping => mapping.GetProperty("id").GetString()!).Order(StringComparer.Ordinal)],
            versions.RootElement.GetProperty("versions").GetArrayLength());
    }

    internal static async Task CreateRegionsStore(ScenarioState state, string name, CancellationToken cancellationToken)
    {
        // One data store is read by POST /datastores/get with its name in the body (GetDataStoreEndpointBase.ReadByBody, FDW-978); no GET names one.
        var read = await state.SendAsAsync(
            Permission.Write, HttpMethod.Post, $"{Routes}/datastores/get",
            JsonSerializer.Serialize(new { name = ScenarioHost.Required(ScenarioHost.DataStoreVariable) }), cancellationToken).ConfigureAwait(false);
        read.Status.ShouldBe(200, read.Body);
        using var first = read.Json();

        var created = await state.SendAsAsync(
            Permission.Write, HttpMethod.Post, $"{Routes}/datastores", JsonSerializer.Serialize(DataSetKindBodies.RegionsStore(name, first.RootElement)),
            cancellationToken).ConfigureAwait(false);
        created.Status.ShouldBe(201, created.Body);
    }

    internal static async Task RemoveStore(ScenarioState state, string name, CancellationToken cancellationToken)
    {
        var answer = await state.SendAsAsync(Permission.Write, HttpMethod.Delete, $"{Routes}/datastores/{name}", null, cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBeOneOf([200, 204], answer.Body);
    }

    internal static async Task Remove(ScenarioState state, string name, CancellationToken cancellationToken)
    {
        var answer = await state.SendAsAsync(Permission.Write, HttpMethod.Delete, $"{Routes}/datasets/{name}", null, cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBeOneOf([200, 204], answer.Body);
    }
}
