using System;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>The routes the abstract data store scenarios call (FDW-8723).</summary>
internal static class AbstractDataStoreCalls
{
    private const string Routes = "/api/v1";

    /// <summary>The path every abstract store of the scenarios plans.</summary>
    internal const string PlannedPath = "Planned";

    internal static string NewName() => $"AbstractPlan{Guid.NewGuid():N}"[..24];

    internal static object Body(string name, string containerType, string? connectionName) => new
    {
        name,
        storeType = "Abstract",
        connectionName,
        isActive = true,
        paths = new[]
        {
            new
            {
                name = PlannedPath,
                physicalPath = "dbo",
                containers = new[]
                {
                    new
                    {
                        id = Guid.NewGuid(),
                        name = "PlannedOrders",
                        containerType,
                        fields = new[] { new { name = "Id", dataType = "int", frameworkDataType = "Int32", isNullable = false, ordinal = 1 } },
                    },
                },
            },
        },
    };

    internal static Task<Answer> Create(ScenarioState state, object body, CancellationToken cancellationToken) =>
        state.SendAsync(HttpMethod.Post, $"{Routes}/datastores", JsonSerializer.Serialize(body), cancellationToken);

    // A tree save: PATCH carries the whole collection of paths the store ends up with, so a path left out is a path removed (UpdateDataStoreRequest.Paths).
    internal static Task<Answer> SavePaths(ScenarioState state, string name, string[] pathNames, CancellationToken cancellationToken) =>
        state.SendAsync(
            HttpMethod.Patch,
            $"{Routes}/datastores/{name}",
            JsonSerializer.Serialize(new
            {
                paths = pathNames.Select(pathName => new
                {
                    name = pathName,
                    physicalPath = "dbo",
                    containers = new[]
                    {
                        new
                        {
                            name = "PlannedOrders",
                            containerType = "Table",
                            fields = new[] { new { name = "Id", dataType = "int", frameworkDataType = "Int32", isNullable = false, ordinal = 1 } },
                        },
                    },
                }).ToArray(),
            }),
            cancellationToken);

    internal static Task<Answer> Delete(ScenarioState state, string name, CancellationToken cancellationToken) =>
        state.SendAsync(HttpMethod.Delete, $"{Routes}/datastores/{name}", null, cancellationToken);

    internal static Task<Answer> Connect(ScenarioState state, string name, string connectionName, CancellationToken cancellationToken) =>
        state.SendAsync(HttpMethod.Patch, $"{Routes}/datastores/{name}/connect", JsonSerializer.Serialize(new { connectionName }), cancellationToken);

    // A discovery takes each of its choices from the request and the route refuses a request that states none (SchemaDiscoveryLog, "a discovery takes each of its choices from the request"),
    // so the step states all five: the refusal under test is the store's (DATA-21451), which only a complete request reaches.
    internal static Task<Answer> Discover(ScenarioState state, string name, CancellationToken cancellationToken) =>
        state.SendAsync(
            HttpMethod.Post,
            $"{Routes}/datastores/-/discover",
            JsonSerializer.Serialize(new { name, excludedSchemas = Array.Empty<string>(), discoverViews = false, discoverIndexes = false, discoverForeignKeys = false, discoverDescriptions = false }),
            cancellationToken);

    // One data store is read by POST /datastores/get with its name in the body (GetDataStoreEndpointBase.ReadByBody, FDW-978).
    internal static async Task<JsonDocument> Read(ScenarioState state, string name, CancellationToken cancellationToken)
    {
        var answer = await state.SendAsAsync(
            Permission.Write, HttpMethod.Post, $"{Routes}/datastores/get", JsonSerializer.Serialize(new { name }), cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBe(200, answer.Body);
        return answer.Json();
    }

    // The scenario connection: the connection of the scenario data store, given only to a person who may read connections.
    internal static async Task<string> ScenarioConnection(ScenarioState state, CancellationToken cancellationToken)
    {
        using var store = await Read(state, ScenarioHost.Required(ScenarioHost.DataStoreVariable), cancellationToken).ConfigureAwait(false);
        var connectionName = store.RootElement.TryGetProperty("connectionName", out var connection) ? connection.GetString() : null;
        return string.IsNullOrWhiteSpace(connectionName)
            ? throw new InvalidOperationException("The scenario data store's answer gives no connection name. It is given only to a person who may read connections (connections:read).")
            : connectionName;
    }

    internal static bool HoldsPathNamed(JsonDocument store, string pathName) =>
        store.RootElement.GetProperty("paths").EnumerateArray()
            .Any(path => string.Equals(path.GetProperty("name").GetString(), pathName, StringComparison.Ordinal));

    internal static bool HoldsPath(JsonDocument store) =>
        store.RootElement.GetProperty("paths").EnumerateArray()
            .Any(path => string.Equals(path.GetProperty("name").GetString(), PlannedPath, StringComparison.Ordinal));

    internal static async Task Remove(ScenarioState state, string name, CancellationToken cancellationToken)
    {
        var answer = await state.SendAsAsync(Permission.Write, HttpMethod.Delete, $"{Routes}/datastores/{name}", null, cancellationToken).ConfigureAwait(false);
        answer.Status.ShouldBeOneOf([200, 204, 404], answer.Body);
    }
}
