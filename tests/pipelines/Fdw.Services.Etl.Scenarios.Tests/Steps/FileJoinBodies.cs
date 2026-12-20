using System;
using System.Linq;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>
/// The request bodies of the file join scenarios. The data set's field names are the files' column names: a file connection answers a joined read
/// with the rows of the first file under its own column names, so a field named otherwise would be read as missing.
/// </summary>
internal static class FileJoinBodies
{
    internal const string Orders = "JoinOrders";
    internal const string Regions = "JoinRegions";

    // A file data store over the scenario's file connection, with one path (the fixture's folder under the connection's root) and the two
    // containers, whose files are {path}/JoinOrders.csv and {path}/JoinRegions.csv.
    internal static object Store(string name)
    {
        var path = ScenarioHost.Required(ScenarioHost.FilePathVariable);
        return new
        {
            name,
            connectionName = ScenarioHost.Required(ScenarioHost.FileConnectionVariable),
            storeType = "FileSystem",
            isActive = true,
            paths = new[]
            {
                new { name = path, physicalPath = path, containers = new[] { Container(Orders, "Id", "Region"), Container(Regions, "Code", "Name") } },
            },
        };
    }

    // Order 1 "East" finds the region "East" either way; order 2 "west" finds "WEST" only when case is ignored; order 3 "North" finds none.
    internal static object DataSet(string name, string store)
    {
        var path = ScenarioHost.Required(ScenarioHost.FilePathVariable);
        return new
        {
            name,
            version = "1.0",
            fields = new[] { Field("Id", true), Field("Region", false), Field("Code", false) },
            sources = new[]
            {
                Source("Orders", store, path, Orders, 1, "Id", "Region"),
                Source("Regions", store, path, Regions, 2, "Code"),
            },
            sourceCombination = "Join",
            joins = new[]
            {
                new { leftSource = "Orders", rightSource = "Regions", joinType = "Inner", columns = new[] { new { leftField = "Region", rightField = "Code" } } },
            },
        };
    }

    // A union of the orders' regions in one store with the region codes in another, so the data set is Federated; it states no strategy (FDW-8481).
    // Every source of a union maps every stored field, so each maps "Region" from its own column.
    internal static object UnionAcrossStores(string name, string first, string second)
    {
        var path = ScenarioHost.Required(ScenarioHost.FilePathVariable);
        return new
        {
            name,
            version = "1.0",
            fields = new[] { Field("Region", false) },
            sources = new[]
            {
                MappedSource("Orders", first, path, Orders, 1, ("Region", "Region")),
                MappedSource("Regions", second, path, Regions, 2, ("Region", "Code")),
            },
            sourceCombination = "Union",
        };
    }

    // One source reading the data set, its output dropped: the run's tracking states how many rows the source passed on.
    internal static object Pipeline(string name, Guid organization, string component, string dataSet) => new
    {
        name,
        orgId = organization,
        implementation = "Graph",
        isEnabled = true,
        linkCapacity = 10,
        maxParallelRuns = 1,
        overflowBehavior = "Refuse",
        components = new[] { new { name = component, kind = "DataSetSource", settings = new { dataSet, batchSize = 10, stage = 1 } } },
        links = Array.Empty<object>(),
        dropped = new[] { new { component, node = "output" } },
    };

    // Two container sources over the files and a merge join of them, inner, on the order's region and the region's code; its output dropped. A file
    // store does not join in the store, so the join is left in memory and the server's setting answers it. The run's tracking states how many rows the
    // join passed on.
    internal static object MergeJoinPipeline(string name, Guid organization, string join, string store)
    {
        var path = ScenarioHost.Required(ScenarioHost.FilePathVariable);
        return new
        {
            name,
            orgId = organization,
            implementation = "Graph",
            isEnabled = true,
            linkCapacity = 10,
            maxParallelRuns = 1,
            overflowBehavior = "Refuse",
            components = new object[]
            {
                ContainerSource("orders", store, path, Orders),
                ContainerSource("regions", store, path, Regions),
                new
                {
                    name = join,
                    kind = "MergeJoin",
                    settings = new
                    {
                        leftKeys = new[] { "Region" },
                        rightKeys = new[] { "Code" },
                        joinKind = "Inner",
                        rightPrefix = "region_",
                        batchSize = 10,
                        stage = 1,
                    },
                },
            },
            links = new[]
            {
                new { from = new { component = "orders", node = "output" }, to = new { component = join, node = "left" } },
                new { from = new { component = "regions", node = "output" }, to = new { component = join, node = "right" } },
            },
            dropped = new[] { new { component = join, node = "output" } },
        };
    }

    private static object ContainerSource(string name, string store, string path, string container) => new
    {
        name,
        kind = "ContainerSource",
        settings = new { dataStore = store, path, container, batchSize = 10, stage = 1 },
    };

    private static object Container(string name, string key, string other) => new
    {
        id = Guid.NewGuid(),
        name,
        containerType = "File",
        format = "Csv",
        // Every choice the delimited reader takes from the container, which states each one (FDW-3823); the Csv format states its separator.
        hasHeader = true,
        continueOnError = false,
        containsQuotedFields = false,
        trim = false,
        fields = new[] { Column(key, 1), Column(other, 2) },
        keys = new[] { new { id = Guid.NewGuid(), name = "PK_" + name, typeId = "Natural", keyFields = new[] { new { fieldName = key, ordinal = 0 } } } },
    };

    private static object Column(string name, int ordinal) => new { name, dataType = "string", frameworkDataType = "String", isNullable = false, ordinal };

    private static object Field(string name, bool isKey) => new { name, dataType = "String", isNullable = false, isKey, isFilterable = true };

    private static object Source(string sourceName, string store, string path, string container, int priority, params string[] fields) =>
        MappedSource(sourceName, store, path, container, priority, [.. fields.Select(field => (field, field))]);

    private static object MappedSource(
        string sourceName, string store, string path, string container, int priority, params (string DataSetField, string SourceField)[] mappings) => new
    {
        sourceName,
        dataStoreName = store,
        // A valid request, kept although the read takes the connection from the data store: this proof is about the join, not the run's access
        // check, which FDW-8247 (2a99fa83c5) changed to judge the store's own connection and proves with its own store-only scenario.
        connectionName = ScenarioHost.Required(ScenarioHost.FileConnectionVariable),
        pathValue = path,
        containerName = container,
        sourceKind = "DataStore",
        priority,
        supportsPredicatePushdown = true,
        fieldMappings = mappings.Select((mapping, ordinal) => new { dataSetFieldName = mapping.DataSetField, sourceFieldName = mapping.SourceField, ordinal }).ToArray(),
    };
}
