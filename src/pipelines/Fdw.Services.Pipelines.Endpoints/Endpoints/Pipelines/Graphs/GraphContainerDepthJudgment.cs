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
    /// <summary>
    /// The 1.8.0 synchronous form of <c>Judge</c>, kept in 1.x for a caller with no awaited context (FDW-9091). It blocks a thread on the settings store: it calls the
    /// awaited overload with <see cref="CancellationToken.None"/> and waits for it, so it answers what the awaited form answers. A request, hosted-service or pipeline path
    /// must not call it: await the overload that takes a <see cref="CancellationToken"/> and pass the caller's token. Removed in 2.0 (FDW-9110).
    /// </summary>
#pragma warning disable VSTHRD002 // Why: the 1.8.0 synchronous form, kept for consumers that cannot await; a released public member is not retired in a 1.x release, so it is removed in 2.0 (FDW-9110) and callers await the overload that takes a CancellationToken (FDW-9091).
    public static IGenericResult Judge(GraphPipelineConfiguration graph, IEffectiveSettingsProvider settings, Guid? tenantId, ILogger logger)
        => Judge(graph, settings, tenantId, logger, CancellationToken.None).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002

    /// <summary>Judges the graph.</summary>
    /// <param name="graph">The graph a save states.</param>
    /// <param name="settings">Where the setting is read.</param>
    /// <param name="tenantId">The caller's tenant, which the setting resolves for before the server's value; none when the caller acts in none.</param>
    /// <param name="logger">The logger a refusal is written to.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Success, or the refusal the save answers.</returns>
    public static async Task<IGenericResult> Judge(GraphPipelineConfiguration graph, IEffectiveSettingsProvider settings, Guid? tenantId, ILogger logger, CancellationToken cancellationToken = default)
    {
        var (component, depth) = GraphContainerDepth.Deepest(graph);
        if (component is null)
        {
            return GenericResult.Success();
        }

        var read = await settings.Read<int>(SettingDefinitions.MaxContainerDepth, tenantId, null, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.Value is not { } stated)
        {
            return read;
        }

        if (!stated.TryGetValue(out var maximum) || maximum <= 0)
        {
            return GenericResult.Failure(GraphImplementationLog.ContainerDepthNotSet(logger, graph.Name, SettingDefinitions.MaxContainerDepth));
        }

        return depth > maximum
            ? GenericResult.Failure(GraphImplementationLog.ContainerTooDeep(logger, graph.Name, component, depth, maximum))
            : GenericResult.Success();
    }
}
