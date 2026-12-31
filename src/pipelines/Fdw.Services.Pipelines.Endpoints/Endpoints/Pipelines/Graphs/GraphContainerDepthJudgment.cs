using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>
/// Judges how deep a graph nests the components that hold components, against the setting <see cref="SettingDefinitions.MaxContainerDepth"/> (FDW-6134). A graph that nests none is
/// not judged and needs no setting; a graph that does is refused when the setting is not set to a positive number, and when it nests deeper than the setting says. No depth is assumed.
/// </summary>
public static class GraphContainerDepthJudgment
{
    /// <summary>Judges the graph.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="graph">The graph a save states.</param>
    /// <param name="settings">Where the setting is read.</param>
    /// <param name="tenantId">The caller's tenant, which the setting resolves for before the server's value; none when the caller acts in none.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Success, or the refusal the save answers.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result> Judge<TOwner>(GraphPipelineConfiguration graph, IEffectiveSettingsProvider settings, Guid? tenantId, ILogger<TOwner> logger, CancellationToken cancellationToken = default)
    {
        var (component, depth) = GraphContainerDepth.Deepest(graph);
        if (component is null)
        {
            return Result.Succeeded();
        }

        var read = await settings.Read<int>(SettingDefinitions.MaxContainerDepth, tenantId, null, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is not { } stated)
        {
            return read.PassUp();
        }

        if (!stated.TryGetValue(out var maximum) || maximum <= 0)
        {
            return Failure.From(GraphImplementationLog<TOwner>.ContainerDepthNotSet(logger, graph.Name, SettingDefinitions.MaxContainerDepth));
        }

        return depth > maximum
            ? Failure.From(GraphImplementationLog<TOwner>.ContainerTooDeep(logger, graph.Name, component, depth, maximum))
            : Result.Succeeded();
    }
}
