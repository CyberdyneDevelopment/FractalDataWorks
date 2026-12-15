using System;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>
/// The request body of the Graph data set scenario (FDW-8269, FDW-8295): POST /datasets/graph and POST /datasets/graph/validate take the same body
/// (CreateGraphDataSetRequest). Every member is read against the route's own checks in the README's table.
/// </summary>
internal static class GraphDataSetBodies
{
    internal const string Component = "orders";

    // The field a data set states under another name than the output field that feeds it.
    internal const string RenamedField = "OrderId";

    // The output a ContainerSource passes its rows on (the file join's merge pipeline links from the same node).
    internal const string Output = "output";

    // One ContainerSource over JoinOrders; no link; the fields out Id and Region, each fed by that component. No `stage`: a data set graph refuses
    // that setting (GraphDataSetComponents.UnsupportedSettings), unlike a pipeline's component.
    internal static object DataSet(string name, string store) => new
    {
        name,
        version = "1.0",
        fieldsOut = new[] { Field("Id", 0, true, "Id"), Field("Region", 1, false, "Region") },
        fieldsOutComponent = Component,
        fieldsOutOutput = Output,
        components = new[]
        {
            new
            {
                name = Component,
                kind = "ContainerSource",
                settings = new { dataStore = store, path = ScenarioHost.Required(ScenarioHost.FilePathVariable), container = FileJoinBodies.Orders, batchSize = 10 },
            },
        },
        links = Array.Empty<object>(),
    };

    // The same data set with its first field out named OrderId and fed by the output field Id (FDW-8516): a read answers a field under its own name, whatever feeds it.
    internal static object RenamedDataSet(string name, string store) => new
    {
        name,
        version = "1.0",
        fieldsOut = new[] { Field(RenamedField, 0, true, "Id"), Field("Region", 1, false, "Region") },
        fieldsOutComponent = Component,
        fieldsOutOutput = Output,
        components = new[]
        {
            new
            {
                name = Component,
                kind = "ContainerSource",
                settings = new { dataStore = store, path = ScenarioHost.Required(ScenarioHost.FilePathVariable), container = FileJoinBodies.Orders, batchSize = 10 },
            },
        },
        links = Array.Empty<object>(),
    };

    // One DataSetSource reading the data set and a Filter tool keeping the rows that meet the condition; the filter's output dropped, so the run's tracking states how many rows it kept.
    internal static object ReadAndKeepPipeline(string name, Guid organization, string read, string keep, string dataSet, string condition) => new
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
            new { name = read, kind = "DataSetSource", settings = new { dataSet, batchSize = 10, stage = 1 } },
            new { name = keep, kind = "Filter", settings = new { filterExpression = condition, stage = 1 } },
        },
        links = new[] { new { from = new { component = read, node = Output }, to = new { component = keep, node = "input" } } },
        dropped = new[] { new { component = keep, node = Output } },
    };

    private static object Field(string name, int ordinal, bool isKey, string fedByField) => new
    {
        name,
        dataType = "String",
        isNullable = false,
        isFilterable = true,
        isKey,
        ordinal,
        fedByComponent = Component,
        fedByField,
    };
}
