using System;

namespace Fdw.Services.Etl.Scenarios.Tests.Steps;

/// <summary>The request bodies of the abstract pipeline scenarios (FDW-8724).</summary>
internal static class AbstractPipelineBodies
{
    internal static object Flow(string direction, string targetKind, string? dataSet, string? dataStore, string? path, string? container) => new
    {
        direction,
        targetKind,
        dataSet,
        dataStore,
        path,
        container,
    };

    // The graph states what a graph pipeline states (linkCapacity, maxParallelRuns, overflowBehavior); only its components and flows differ.
    internal static object Graph(string name, Guid organization, object[] components, object[] flows) => new
    {
        name,
        orgId = organization,
        implementation = "Graph",
        isEnabled = true,
        linkCapacity = 10,
        maxParallelRuns = 1,
        overflowBehavior = "Refuse",
        components,
        links = Array.Empty<object>(),
        dropped = components.Length == 0 ? Array.Empty<object>() : [new { component = "read", node = "output" }],
        intendedFlows = flows,
    };

    // One SQL source, its output dropped: a graph with no destination needs no table of its own.
    internal static object Source() => new
    {
        name = "read",
        kind = "SqlSource",
        settings = new
        {
            dataStore = ScenarioHost.Required(ScenarioHost.DataStoreVariable),
            script = "SELECT 1 AS Id",
            maxRows = 10,
            batchSize = 10,
            stage = 1,
        },
    };

    internal static object[] ReadsStoreWritesDataSet() =>
    [
        Flow("Reads", "DataStore", null, "PlannedOrders", null, null),
        Flow("Writes", "DataSet", "PlannedSummary", null, null, null),
    ];
}
