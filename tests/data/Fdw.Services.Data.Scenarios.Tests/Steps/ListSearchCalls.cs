using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>The calls the description search steps of the data store, container and data view lists share.</summary>
internal static class ListSearchCalls
{
    internal const string Routes = "/api/v1";

    /// <summary>A search request's query: the text, how it matches, the page and whether the total is asked for.</summary>
    internal static string Query(string text, string? match, int? skip, int? take, bool total)
    {
        var query = $"?q={Uri.EscapeDataString(text)}";
        if (match is not null)
            query += $"&match={Uri.EscapeDataString(match)}";
        if (skip is { } from)
            query += string.Create(CultureInfo.InvariantCulture, $"&skip={from}");
        if (take is { } most)
            query += string.Create(CultureInfo.InvariantCulture, $"&take={most}");
        if (total)
            query += "&total=true";
        return query;
    }

    internal static Task<Answer> Get(ScenarioState state, Permission person, string route, CancellationToken cancellationToken) =>
        state.SendAsAsync(person, HttpMethod.Get, route, null, cancellationToken);

    /// <summary>
    /// Creates a data store over the connection of the scenario data store, with one path of that store's physical path and the containers given.
    /// </summary>
    internal static async Task CreateStore(
        ScenarioState state, string name, string? description, string? pathDescription, IReadOnlyList<object> containers, CancellationToken cancellationToken)
    {
        using var first = await ReadStore(state, ScenarioHost.Required(ScenarioHost.DataStoreVariable), cancellationToken).ConfigureAwait(false);

        var pathName = ScenarioHost.Required(ScenarioHost.PathVariable);
        var path = Named(first.RootElement.GetProperty("paths"), pathName);
        var connectionName = first.RootElement.TryGetProperty("connectionName", out var connection) ? connection.GetString() : null;
        if (string.IsNullOrWhiteSpace(connectionName))
            throw new InvalidOperationException(
                "The scenario data store's answer gives no connection name. It is given only to a person who may read connections (connections:read).");

        var body = new
        {
            name,
            description,
            connectionName,
            storeType = first.RootElement.GetProperty("storeType").GetString(),
            isActive = true,
            paths = new[] { new { name = pathName, physicalPath = path.GetProperty("pathValue").GetString(), description = pathDescription, containers } },
        };
        var created = await state.SendAsAsync(
            Permission.Write, HttpMethod.Post, $"{Routes}/datastores", JsonSerializer.Serialize(body), cancellationToken).ConfigureAwait(false);
        created.Status.ShouldBe(201, created.Body);
    }

    /// <summary>A container of one Int32 column with a key on it; the descriptions given are the column's and the key's.</summary>
    internal static object Container(string name, string? fieldDescription, string? keyDescription) => new
    {
        id = Guid.NewGuid(),
        name,
        containerType = "Table",
        fields = new[] { new { name = "Id", dataType = "int", frameworkDataType = "Int32", isNullable = false, ordinal = 1, description = fieldDescription } },
        keys = new[]
        {
            new { id = Guid.NewGuid(), name = $"PK_{name}", typeId = "Surrogate", description = keyDescription, keyFields = new[] { new { fieldName = "Id", ordinal = 0 } } },
        },
    };

    /// <summary>A container of one Int32 column of the name given, with a key on it; the description given is the column's (FDW-8149).</summary>
    internal static object NamedField(string name, string fieldName, string? fieldDescription) => new
    {
        id = Guid.NewGuid(),
        name,
        containerType = "Table",
        fields = new[] { new { name = fieldName, dataType = "int", frameworkDataType = "Int32", isNullable = false, ordinal = 1, description = fieldDescription } },
        keys = new[] { new { id = Guid.NewGuid(), name = $"PK_{name}", typeId = "Surrogate", keyFields = new[] { new { fieldName, ordinal = 0 } } } },
    };

    internal static async Task DescribeStore(ScenarioState state, string name, string description, CancellationToken cancellationToken)
    {
        var answer = await state.SendAsAsync(
            Permission.Write, HttpMethod.Patch, $"{Routes}/datastores/{name}", JsonSerializer.Serialize(new { description }), cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
    }

    internal static async Task<string> StoreId(ScenarioState state, string name, CancellationToken cancellationToken)
    {
        using var store = await ReadStore(state, name, cancellationToken).ConfigureAwait(false);
        return store.RootElement.GetProperty("id").GetString()!;
    }

    internal static async Task<string> PathId(ScenarioState state, string storeName, string pathName, CancellationToken cancellationToken)
    {
        using var store = await ReadStore(state, storeName, cancellationToken).ConfigureAwait(false);
        return Named(store.RootElement.GetProperty("paths"), pathName).GetProperty("id").GetString()!;
    }

    /// <summary>Makes a tag owned by the first owner the person may give a tag to, and puts it on each data store.</summary>
    internal static async Task Tag(ScenarioState state, string tag, IReadOnlyList<string> storeNames, CancellationToken cancellationToken)
    {
        using var owners = await Read(state, $"{Routes}/tags/owners", cancellationToken).ConfigureAwait(false);
        var owner = owners.RootElement.GetProperty("items").EnumerateArray().First();
        var body = new { name = tag, ownerKind = owner.GetProperty("kind").GetString(), ownerId = owner.GetProperty("id").GetString() };
        var created = await state.SendAsAsync(
            Permission.Write, HttpMethod.Post, $"{Routes}/tags", JsonSerializer.Serialize(body), cancellationToken).ConfigureAwait(false);
        created.Status.ShouldBe(201, created.Body);

        foreach (var storeName in storeNames)
        {
            var id = await StoreId(state, storeName, cancellationToken).ConfigureAwait(false);
            // The route reads its request from the route, but the endpoint refuses a POST with no body (EmptyBody, scen-desc-170), so it is sent an empty object.
            var linked = await state.SendAsAsync(Permission.Write, HttpMethod.Post, $"{Routes}/tags/{tag}/things/DataStore/{id}", "{}", cancellationToken).ConfigureAwait(false);
            linked.Status.ShouldBeOneOf([200, 201, 204], linked.Body);
        }
    }

    internal static async Task CreateView(
        ScenarioState state, string name, string? displayName, string? description, string? subjectDataSetId, string? parentName, CancellationToken cancellationToken)
    {
        var body = new { name, displayName, description, subjectDataSetId = subjectDataSetId ?? Guid.Empty.ToString("D"), parentName };
        var answer = await state.SendAsAsync(
            Permission.Write, HttpMethod.Post, $"{Routes}/data-views", JsonSerializer.Serialize(body), cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBe(201, answer.Body);
    }

    internal static async Task DescribeView(ScenarioState state, string name, string description, CancellationToken cancellationToken)
    {
        var answer = await state.SendAsAsync(
            Permission.Write, HttpMethod.Patch, $"{Routes}/data-views/{name}", JsonSerializer.Serialize(new { description }), cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
    }

    internal static async Task<string> DataSetId(ScenarioState state, string name, CancellationToken cancellationToken)
    {
        using var dataSet = await Read(state, $"{Routes}/datasets/{name}", cancellationToken).ConfigureAwait(false);
        return dataSet.RootElement.GetProperty("id").GetString()!;
    }

    internal static async Task Remove(ScenarioState state, string route, CancellationToken cancellationToken)
    {
        var answer = await state.SendAsAsync(Permission.Write, HttpMethod.Delete, $"{Routes}/{route}", null, cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBeOneOf([200, 204], answer.Body);
    }

    // One data store is read by POST /datastores/get with its name in the body (GetDataStoreEndpointBase.ReadByBody, FDW-978); no GET reads one.
    private static async Task<JsonDocument> ReadStore(ScenarioState state, string name, CancellationToken cancellationToken)
    {
        var answer = await state.SendAsAsync(
            Permission.Write, HttpMethod.Post, $"{Routes}/datastores/get", JsonSerializer.Serialize(new { name }), cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
        return answer.Json();
    }

    private static async Task<JsonDocument> Read(ScenarioState state, string route, CancellationToken cancellationToken)
    {
        var answer = await Get(state, Permission.Write, route, cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
        return answer.Json();
    }

    private static JsonElement Named(JsonElement items, string name) =>
        items.EnumerateArray().Single(item => string.Equals(item.GetProperty("name").GetString(), name, StringComparison.OrdinalIgnoreCase));
}
