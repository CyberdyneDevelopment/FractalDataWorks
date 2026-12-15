using System;
using System.Linq;
using Fdw.Services.Pipelines.Abstractions;

namespace Fdw.Services.Etl.Graphs;

/// <summary>
/// Which component of a graph being written is one the stored graph already has (FDW-8120): the one of the same name, compared without regard to case, as a
/// graph compares its names. It keeps its id, so what refers to a component by id, such as an evaluation, stays on it across an update. A renamed component is
/// a new one.
/// </summary>
public static class GraphComponentIdentity
{
    /// <summary>Gives each component of <paramref name="next"/> that the stored graph already has the id it has there.</summary>
    /// <param name="stored">The stored pipeline; only a graph has components to keep.</param>
    /// <param name="next">The graph being written over it, whose components state no stored id.</param>
    public static void Keep(IPipelineImplementationConfiguration stored, GraphPipelineConfiguration next)
    {
        if (stored is not GraphPipelineConfiguration graph)
        {
            return;
        }

        var ids = graph.Components.ToDictionary(component => component.Name, component => component.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var component in next.Components)
        {
            if (ids.TryGetValue(component.Name, out var id))
            {
                component.Id = id;
            }
        }
    }
}
