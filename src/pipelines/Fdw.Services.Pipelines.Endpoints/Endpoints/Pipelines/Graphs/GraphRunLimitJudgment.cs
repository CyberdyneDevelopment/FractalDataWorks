using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Etl.Execution;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Pipelines.Abstractions.Runs;
using Fdw.Services.Settings;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Pipelines.Endpoints;

/// <summary>
/// Judges the time and step limits a graph pipeline states against the ceilings in force, at the save (FDW-6718), by the one rule the start uses
/// (<see cref="PipelineRunLimitCeilings"/>), so a value no run could start with is refused when it is written and not at the first run.
/// </summary>
/// <remarks>
/// Only a pipeline whose type runs at once is judged: the ceilings are the settings of the at-once run mode, and a queued pipeline that states limits is never started by that
/// runner. A caller who acts in no tenant has no ceilings to be judged against, so a save that states limits is refused, never let through unjudged.
/// </remarks>
public static class GraphRunLimitJudgment
{
    /// <summary>Judges the limits a graph states.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="graph">The graph as read from the request.</param>
    /// <param name="settings">The effective settings the ceilings are read from.</param>
    /// <param name="tenantId">The tenant the caller acts in, or null when it acts in none.</param>
    /// <param name="logger">The logger the refusal is written to.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A success, or a failure for each value above its ceiling (PIPELINERUN-20841), for a ceiling that is not set (PIPELINERUN-20844), or for a caller with no tenant.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result> Judge<TOwner>(GraphPipelineConfiguration graph, IEffectiveSettingsProvider settings, Guid? tenantId, ILogger<TOwner> logger, CancellationToken cancellationToken = default)
    {
        // Why first (FDW-6134): how deep components nest is judged for every graph pipeline, whatever its type; the run limits below only for one that runs at once.
        var depth = await GraphContainerDepthJudgment.Judge(graph, settings, tenantId, logger, cancellationToken).ConfigureAwait(false);
        if (!depth.IsSuccess)
            return depth;

        var type = PipelineTypes.ByName(graph.Implementation);
        if (ReferenceEquals(type, PipelineTypes.NotFound) || PipelineRunModes.ByName(type.RunModeName) is not AtOncePipelineRunMode)
            return Result.Succeeded();

        if (graph.MaxRunSeconds is null && graph.MaxSteps is null)
            return Result.Succeeded();

        if (tenantId is not { } tenant)
            return Failure.From(GraphImplementationLog<TOwner>.LimitsNeedATenant(logger, graph.Name));

        var ceilings = await PipelineRunLimitCeilings.Read(settings, tenant, logger, cancellationToken).ConfigureAwait(false);
        if (!ceilings.HasSucceeded(out var ceilingsValue) || ceilingsValue is not { } inForce)
            return ceilings.PassUp();

        return PipelineRunLimitCeilings.Judge(graph.Name, graph.MaxRunSeconds, graph.MaxSteps, inForce, logger);
    }
}
