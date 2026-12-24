using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Results;
using Fdw.Services.Data;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Services.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>
/// Reads an abstract pipeline whole, changes its intended flows and saves it by the same judgment every graph save meets (FDW-8724), so the two flow routes
/// repeat no rule: a flow is judged by its validator, and a flow beside components is refused with the graph.
/// </summary>
internal static class IntendedFlowEdits
{
    /// <summary>Reads the graph pipeline the route names, whole.</summary>
    internal static async Task<IGenericResult<GraphPipelineConfiguration>> Read(IPipelineConfigurationProvider provider, string name, ILogger logger, CancellationToken ct)
    {
        var read = await provider.Get(name, ct).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return read.ToNewResult<GraphPipelineConfiguration>();
        }

        return read.Value switch
        {
            null => GenericResult<GraphPipelineConfiguration>.Failure(ServicesResultCodes.ByName("ConfigurationNotFound"), logger),
            GraphPipelineConfiguration graph => GenericResult<GraphPipelineConfiguration>.Success(graph),
            var other => GraphRefusal.Of<GraphPipelineConfiguration>($"the pipeline '{name}' is a {other.Implementation} pipeline, not a graph", logger),
        };
    }

    /// <summary>Gets whether the pipeline states a flow that reads or writes the same target the same way: a flow is stated once.</summary>
    internal static bool States(GraphPipelineConfiguration graph, PipelineIntendedFlowConfiguration flow) => graph.IntendedFlows.Any(stated =>
        string.Equals(stated.Direction, flow.Direction, StringComparison.Ordinal)
        && string.Equals(stated.TargetKind, flow.TargetKind, StringComparison.Ordinal)
        && string.Equals(stated.DataSetName, flow.DataSetName, StringComparison.OrdinalIgnoreCase)
        && string.Equals(stated.DataStoreName, flow.DataStoreName, StringComparison.OrdinalIgnoreCase)
        && string.Equals(stated.PathName, flow.PathName, StringComparison.OrdinalIgnoreCase)
        && string.Equals(stated.ContainerName, flow.ContainerName, StringComparison.OrdinalIgnoreCase));

    /// <summary>Saves the graph through the judgment of every graph save, which keeps the pipeline's id.</summary>
    internal static Task<IGenericResult<GraphPayload>> Save(
        IPipelineConfigurationProvider provider, GraphPipelineConfiguration graph, IDataSetConfigurationProvider dataSets, IDataStoreConfigurationProvider dataStores,
        HttpContext http, ILogger logger, CancellationToken ct) =>
        GraphSave.Update(provider, graph, dataSets, dataStores, GraphScriptPermission.For(http), GraphHostStorePermission.For(http), logger, ct);
}
