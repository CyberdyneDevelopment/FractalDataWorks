using System;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>
/// The request body of the Graph data set scenario (FDW-8269, FDW-8295): POST /datasets/graph and POST /datasets/graph/validate take the same body
/// (CreateGraphDataSetRequest). Every member is read against the route's own checks in the README's table.
/// </summary>
internal static class GraphDataSetBodies
{
    internal const string Component = "orders";

    // The output a ContainerSource passes its rows on (the file join's merge pipeline links from the same node).
    internal const string Output = "output";

    // One ContainerSource over JoinOrders; no link; the fields out Id and Region, each fed by that component. No `stage`: a data set graph refuses
    // that setting (GraphDataSetComponents.UnsupportedSettings), unlike a pipeline's component.
    internal static object DataSet(string name, string store) => new
    {
        name,
        version = "1.0",
        fieldsOut = new[] { Field("Id", 0, isKey: true), Field("Region", 1, isKey: false) },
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

    private static object Field(string name, int ordinal, bool isKey) => new
    {
        name,
        dataType = "String",
        isNullable = false,
        isFilterable = true,
        isKey,
        ordinal,
        fedByComponent = Component,
        fedByField = name,
    };
}
