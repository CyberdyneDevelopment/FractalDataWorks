using Fdw.Results;
using Fdw.Services.Etl.Graphs;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using System;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>
/// The type a create from a template makes (FDW-6718): the type the template was saved as, read from the stored row. The request takes no type of its own: one that is
/// stated and differs is refused, and a stored template that states none is a coded failure, never a graph.
/// </summary>
public static class GraphTemplateType
{
    /// <summary>Chooses the type a create from <paramref name="template"/> makes.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="template">The stored template.</param>
    /// <param name="requested">What the request states, or null when it states none.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <returns>The template's type, or the coded refusal.</returns>
    [ReturnsResultCodes(20846, 20848)]
    public static Result<string> Of<TOwner>(GraphPipelineConfiguration template, string? requested, ILogger<TOwner>? logger = null)
    {
        var log = logger ?? NullLogger<TOwner>.Instance;
        if (string.IsNullOrWhiteSpace(template.Implementation))
            return Failure.From(GraphImplementationLog<TOwner>.ImplementationNotStated(log, $"The stored template '{template.Name}'"));

        return string.IsNullOrWhiteSpace(requested) || string.Equals(requested, template.Implementation, StringComparison.Ordinal)
            ? Result<string>.Succeeded(template.Implementation)
            : Failure.From(GraphImplementationLog<TOwner>.ImplementationChanged(log, requested, template.Implementation));
    }
}
