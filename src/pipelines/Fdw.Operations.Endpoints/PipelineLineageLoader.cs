using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Pipelines.Abstractions;
using Microsoft.Extensions.Logging;
using Fdw.Web.RestEndpoints.Logging;

namespace Fdw.Operations.Endpoints;

/// <summary>
/// Loads every configured pipeline for lineage through <see cref="IPipelineConfigurationProvider"/>.
/// </summary>
/// <remarks>
/// Why whole: what a graph pipeline reads and writes is named in the settings of its components, so the list is read as records and
/// each graph is then read whole, as the workspace map reads it. A pipeline listed with its steps already is not read again.
/// </remarks>
internal static class PipelineLineageLoader
{
    /// <summary>
    /// Reads and projects every configured pipeline, handing a failed read back to the caller. A pipeline that carries no ETL linkage is a
    /// node without lines.
    /// </summary>
    /// <remarks>
    /// For a caller that roots a graph at the pipelines: an empty list from a failed read would
    /// read as "no pipelines exist" and blank the graph silently, so the failure travels instead.
    /// </remarks>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="provider">The pipeline domain provider.</param>
    /// <param name="logger">Logger for verbose load tracing.</param>
    /// <param name="ct">Cancellation token.</param>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<IReadOnlyList<PipelineLineageRecord>>> Read<TOwner>(
        IPipelineConfigurationProvider provider,
        ILogger<TOwner> logger,
        CancellationToken ct)
    {
        var configured = await provider.Get(ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, ct).ConfigureAwait(false);
        if (!configured.HasSucceeded(out var configuredValue))
            return configured.PassUp<IReadOnlyList<PipelineLineageRecord>>();

        var pipelines = configuredValue!;
        ApiEndpointLog<TOwner>.PipelineHeadersLoaded(logger, pipelines.Count);

        var records = new List<PipelineLineageRecord>(pipelines.Count);
        var nodeOnlyCount = 0;

        foreach (var pipeline in pipelines)
        {
            var whole = await Whole(provider, pipeline, ct).ConfigureAwait(false);
            if (!whole.HasSucceeded(out var wholeValue))
                return whole.PassUp<IReadOnlyList<PipelineLineageRecord>>();

            var record = PipelineLineageProjection.From(wholeValue!, logger);
            if (record.Uses.Count == 0)
                nodeOnlyCount++;

            records.Add(record);
        }

        ApiEndpointLog<TOwner>.PipelinesProjectedForLineage(logger, records.Count, nodeOnlyCount);
        return Result<IReadOnlyList<PipelineLineageRecord>>.Succeeded(records);
    }

    /// <summary>Reads every configured graph pipeline whole (FDW-2157), for what needs the graph and not only what it uses.</summary>
    /// <param name="provider">The pipeline domain provider.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The graph pipelines; a failed read is handed back, never an empty list.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<IReadOnlyList<GraphPipelineConfiguration>>> ReadGraphs(
        IPipelineConfigurationProvider provider,
        CancellationToken ct)
    {
        var configured = await provider.Get(ConfigurationLevels.RecordOnly, ConfigurationReadOptions.WithoutFilledMembers, ct).ConfigureAwait(false);
        if (!configured.HasSucceeded(out var configuredValue))
            return configured.PassUp<IReadOnlyList<GraphPipelineConfiguration>>();

        var graphs = new List<GraphPipelineConfiguration>();
        foreach (var pipeline in configuredValue!)
        {
            var whole = await Whole(provider, pipeline, ct).ConfigureAwait(false);
            if (!whole.HasSucceeded(out var wholeValue))
                return whole.PassUp<IReadOnlyList<GraphPipelineConfiguration>>();

            if (wholeValue is GraphPipelineConfiguration graph)
                graphs.Add(graph);
        }

        return Result<IReadOnlyList<GraphPipelineConfiguration>>.Succeeded(graphs);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<IPipelineImplementationConfiguration>> Whole(
        IPipelineConfigurationProvider provider,
        IPipelineImplementationConfiguration pipeline,
        CancellationToken ct)
    {
        if (pipeline is not GraphPipelineConfiguration graph || graph.Components.Count > 0)
            return Result<IPipelineImplementationConfiguration>.Succeeded(pipeline);

        return await provider.Get(pipeline.Id, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, ct).ConfigureAwait(false);
    }
}
