using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Fdw.Services.Data.Scenarios.Tests.Steps;

/// <summary>The calls the scenarios about a connection that serves a purpose make (FDW-10801).</summary>
internal static class PurposedConnectionCalls
{
    /// <summary>The platform administrator: the seeded Admin role in the global tenant.</summary>
    internal const Permission Administrator = Permission.Secrets;

    private const string Routes = "/api/v1";
    private const string Purpose = "DocumentRecords";
    private const string ContainerName = "PlannedOrders";

    internal static Task<Answer> Make(ScenarioState state, Permission person, string name, string connection, CancellationToken cancellationToken) =>
        Send(state, person, HttpMethod.Post, "/datastores", new
        {
            name,
            connectionName = connection,
            isActive = true,
            paths = new[] { Path(AbstractDataStoreCalls.PlannedPath) },
        }, cancellationToken);

    internal static Task<Answer> Connect(ScenarioState state, Permission person, string name, string connection, CancellationToken cancellationToken) =>
        Send(state, person, HttpMethod.Patch, $"/datastores/{name}/connect", new { connectionName = connection }, cancellationToken);

    internal static Task<Answer> Preview(ScenarioState state, Permission person, string name, CancellationToken cancellationToken) =>
        Send(state, person, HttpMethod.Post, "/schema/preview",
            new { dataStoreName = name, pathName = AbstractDataStoreCalls.PlannedPath, containerName = ContainerName, maxRows = 1 }, cancellationToken);

    internal static Task<Answer> Discover(ScenarioState state, Permission person, string name, CancellationToken cancellationToken) =>
        Send(state, person, HttpMethod.Post, "/datastores/-/discover", new
        {
            name,
            excludedSchemas = Array.Empty<string>(),
            discoverViews = false,
            discoverIndexes = false,
            discoverForeignKeys = false,
            discoverDescriptions = false,
        }, cancellationToken);

    internal static Task<Answer> SavePath(ScenarioState state, Permission person, string name, CancellationToken cancellationToken) =>
        Send(state, person, HttpMethod.Patch, $"/datastores/{name}", new { paths = new[] { Path("Other") } }, cancellationToken);

    internal static Task<Answer> ReadSchema(ScenarioState state, Permission person, string connection, CancellationToken cancellationToken) =>
        Send(state, person, HttpMethod.Get,
            $"/connections/{connection}/schema-graph?ExcludedSchemas=sys&IncludeOnlySchemas=doc&DiscoverViews=false&DiscoverIndexes=false&DiscoverForeignKeys=false&DiscoverDescriptions=false",
            null, cancellationToken);

    internal static Task<Answer> MakeTable(ScenarioState state, Permission person, string connection, CancellationToken cancellationToken) =>
        Send(state, person, HttpMethod.Post, $"/connections/{connection}/execute-ddl",
            new { schemaName = "doc", tableName = $"Scenario{Guid.NewGuid():N}", columns = new[] { new { name = "Id", sqlType = "INT" } } }, cancellationToken);

    internal static Task<Answer> Grant(ScenarioState state, Guid tenant, string connection, CancellationToken cancellationToken) =>
        Send(state, Administrator, HttpMethod.Post, $"/tenants/{tenant:D}/connection-grants",
            new { connectionName = connection, purpose = Purpose, mayRegisterOwn = false }, cancellationToken);

    internal static Task<Answer> Revoke(ScenarioState state, Guid tenant, string connection, CancellationToken cancellationToken) =>
        Send(state, Administrator, HttpMethod.Delete, $"/tenants/{tenant:D}/connection-grants/{Purpose}/{connection}", null, cancellationToken);

    internal static Task<Answer> Remove(ScenarioState state, string name, CancellationToken cancellationToken) =>
        Send(state, Permission.TenantAdministrator, HttpMethod.Delete, $"/datastores/{name}", null, cancellationToken);

    private static object Path(string name) => new
    {
        name,
        physicalPath = "dbo",
        containers = new[]
        {
            new
            {
                id = Guid.NewGuid(),
                name = ContainerName,
                containerType = "Table",
                fields = new[] { new { name = "Id", dataType = "int", frameworkDataType = "Int32", isNullable = false, ordinal = 1 } },
            },
        },
    };

    private static Task<Answer> Send(ScenarioState state, Permission person, HttpMethod method, string route, object? body, CancellationToken cancellationToken) =>
        state.SendAsAsync(person, method, $"{Routes}{route}", body is null ? null : JsonSerializer.Serialize(body), cancellationToken);
}
