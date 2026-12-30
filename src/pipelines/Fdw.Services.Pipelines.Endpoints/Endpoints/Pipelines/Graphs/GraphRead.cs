using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>
/// Reads a graph pipeline by name (FDW-1396).
/// </summary>
public static class GraphRead
{
    /// <summary>Reads a graph.</summary>
    /// <param name="provider">The pipeline domain's configuration provider.</param>
    /// <param name="name">The pipeline's name.</param>
    /// <param name="logger">The logger a refusal writes its line to.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>
    /// The graph; success with no value when no pipeline has the name; the failure when the pipeline cannot be read; a refusal
    /// when the pipeline is not a graph, so a linear pipeline is never answered as an empty one.
    /// </returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<GraphPayload?>> Find(IPipelineConfigurationProvider provider, string name, ILogger logger, CancellationToken ct)
    {
        var read = await provider.Get(name, ct).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue))
        {
            return read.PassUp<GraphPayload?>();
        }

        if (readValue is null)
        {
            return Result<GraphPayload?>.NoValue();
        }

        return readValue is GraphPipelineConfiguration graph
            ? Result<GraphPayload?>.Succeeded(GraphPayloadWriter.Write(graph))
            : GraphRefusal.Of<GraphPayload?>($"the pipeline '{name}' is a {readValue.Implementation} pipeline, not a graph", logger);
    }

    /// <summary>Reads a graph that was just written.</summary>
    /// <param name="provider">The pipeline domain's configuration provider.</param>
    /// <param name="name">The pipeline's name.</param>
    /// <param name="logger">The logger a refusal writes its line to.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The graph, or the failure to read it back.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<GraphPayload>> Read(IPipelineConfigurationProvider provider, string name, ILogger logger, CancellationToken ct)
    {
        var found = await Find(provider, name, logger, ct).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue))
        {
            return found.PassUp<GraphPayload>();
        }

        return foundValue is { } payload
            ? Result<GraphPayload>.Succeeded(payload)
            : GraphRefusal.Of<GraphPayload>($"the pipeline '{name}' was saved and cannot be read back", logger);
    }
}
