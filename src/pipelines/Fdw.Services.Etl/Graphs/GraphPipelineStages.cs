using System.Collections.Generic;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Flow;
using Fdw.Services.Etl.Graphs.Building;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Graphs;

/// <summary>Reads the stage containers a graph pipeline's loads write for a run given these values (FDW-8482).</summary>
/// <remarks>
/// Why beside <see cref="GraphPipelineUses"/> and not in it: the uses say what a pipeline reads and writes for lineage and for the claims runs
/// make on each other, which a stage is no part of. A run still writes it, so whoever judges a run's writes reads it here, from the same rendering
/// of the components.
/// </remarks>
public static class GraphPipelineStages
{
    /// <summary>Lists the stage containers of a pipeline's components, rendered with the run's values.</summary>
    /// <param name="graph">The pipeline, read whole.</param>
    /// <param name="parameters">The run's typed values by parameter name.</param>
    /// <param name="logger">The logger the failures are written to.</param>
    /// <returns>The stages, or the failure that names the parameter the run was not given.</returns>
    public static IGenericResult<IReadOnlyList<PipelineStageUse>> Of(
        GraphPipelineConfiguration graph, IReadOnlyDictionary<string, object?> parameters, ILogger logger)
    {
        var scope = GraphScope.RenderValues(graph, parameters, logger);
        if (scope.IsFailure || scope.Value is null)
        {
            return scope.ToNewResult<IReadOnlyList<PipelineStageUse>>();
        }

        var stages = new List<PipelineStageUse>();
        foreach (var component in graph.Components)
        {
            if (ComponentTypes.ByName(component.ComponentType).IsAction)
            {
                continue;
            }

            var rendered = ComponentParameters.Render(component, scope.Value, logger);
            if (rendered.IsFailure || rendered.Value is not { } built)
            {
                return rendered.ToNewResult<IReadOnlyList<PipelineStageUse>>();
            }

            if (!string.IsNullOrWhiteSpace(built.StageContainer))
            {
                stages.Add(new PipelineStageUse(built.DataSetName, built.DataStoreName, built.PathName, built.StageContainer));
            }
        }

        return GenericResult<IReadOnlyList<PipelineStageUse>>.Success(stages);
    }
}
