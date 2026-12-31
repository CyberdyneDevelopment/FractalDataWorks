using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Abstractions.OptionTypes;
using Fdw.Services.Etl.Execution.Claims;
using Fdw.Services.Etl.Graphs;
using Fdw.Services.Pipelines.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// Works out what one pipeline run needs from the scheduler: the cap of its pipeline and the key its pipeline states (FDW-3117, FDW-8012).
/// </summary>
/// <remarks>
/// <para>
/// Every claim of a graph pipeline carries the pipeline's cap (FDW-3117): how many of its runs may be in flight at once, and whether a
/// run past that waits its turn, is refused or is held until a set time (FDW-3129), all read from the pipeline. A pipeline that states neither in a usable way fails the run,
/// and no number or behavior is assumed.
/// </para>
/// <para>
/// Nothing a run writes decides whether it starts or waits (FDW-9066): the tables and files a pipeline writes are not read, resolved or compared for the claim. A person who wants two
/// runs to take turns states it, with a claim key on the pipeline, a lower cap, or projects and dependencies. No claim takes the whole host (FDW-8763), and a pipeline that is not a graph
/// states no cap.
/// </para>
/// </remarks>
public static class PipelineRunClaims
{
    private static readonly IReadOnlyDictionary<string, object?> NoParameters = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Works out the claim of a run.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="request">The run.</param>
    /// <param name="configuration">The pipeline, read whole; <see langword="null"/> when no pipeline has the id.</param>
    /// <param name="limits">The limits read for the run.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The claim, or the failure naming the pipeline and the value it does not state.</returns>
    [ReturnsResultCodes(22111, 91010)]
    public static Result<PipelineRunClaim> For<TOwner>(
        PipelineExecutionRequest request,
        IPipelineImplementationConfiguration? configuration,
        PipelineRunLimitValues limits,
        ILogger<TOwner> logger)
    {
        var needed = Needs(request, configuration, limits, logger);
        return needed.HasSucceeded(out var neededValue) && neededValue is { } claim
            ? Result<PipelineRunClaim>.Succeeded(claim with { StatedKey = StatedKeyOf(request, configuration, logger) })
            : needed;
    }

    // The key the pipeline states for the run (FDW-8012), expanded as the claim step expands it. A template that cannot be expanded is logged by the expansion; the run's claim step refuses the run with it.
    private static string? StatedKeyOf<TOwner>(PipelineExecutionRequest request, IPipelineImplementationConfiguration? configuration, ILogger<TOwner> logger)
    {
        if (configuration is not IClaimKeyPipelineConfiguration { ClaimKeyTemplate: { Length: > 0 } template })
        {
            return null;
        }

        var expanded = PipelineRunClaimKeyTemplate.Expand(template, request.Parameters is { } supplied ? supplied : NoParameters, logger);
        if (!expanded.HasSucceeded(out var expandedValue))
        {
            // Ended here: the run's claim step refuses the run with it.
            expanded.LogAndEnd(reason => reason);
            return null;
        }

        return expandedValue;
    }

    [ReturnsResultCodes(22111, 91010)]
    private static Result<PipelineRunClaim> Needs<TOwner>(
        PipelineExecutionRequest request,
        IPipelineImplementationConfiguration? configuration,
        PipelineRunLimitValues limits,
        ILogger<TOwner> logger)
    {
        var run = new PipelineRunIdentity(request.ExecutionId, request.PipelineId, request.PipelineName, request.TenantId, request.ScheduleName, request.ScheduleId);
        if (configuration is not GraphPipelineConfiguration graph)
        {
            return Result<PipelineRunClaim>.Succeeded(PipelineRunClaim.Of(run, limits, null));
        }

        var cap = CapOf(request, graph, logger);
        return cap.HasSucceeded(out var capValue) && capValue is { } runCap
            ? Result<PipelineRunClaim>.Succeeded(PipelineRunClaim.Of(run, limits, runCap))
            : cap.PassUp<PipelineRunClaim>();
    }

    // The pipeline is named by its id; runs of it count together whatever its name is at the time.
    [ReturnsResultCodes(22111)]
    private static Result<PipelineRunCap> CapOf<TOwner>(PipelineExecutionRequest request, GraphPipelineConfiguration graph, ILogger<TOwner> logger)
    {
        if (graph.MaxParallelRuns < 1)
        {
            return Failure.From(
                PipelineRunSchedulerLog<TOwner>.ParallelismInvalid(logger, request.PipelineName, "maxParallelRuns", $"{graph.MaxParallelRuns} is not at least one"));
        }

        var behavior = OverflowBehaviors.ByName(graph.OverflowBehavior);
        if (ReferenceEquals(behavior, OverflowBehaviors.NotFound))
        {
            return Failure.From(PipelineRunSchedulerLog<TOwner>.ParallelismInvalid(
                logger, request.PipelineName, "overflowBehavior", $"'{graph.OverflowBehavior}' is not one of {nameof(OverflowBehaviors)}"));
        }

        PipelineDelayedStart? delay = null;
        if (behavior.HoldsWhenFull)
        {
            var problems = PipelineDelayedStart.TryRead(graph.DelayedStartSeconds, graph.DelayedStartTimeOfDay, graph.DelayedStartTimeZoneId, out delay);
            if (problems.Count > 0)
            {
                return Failure.From(PipelineRunSchedulerLog<TOwner>.ParallelismInvalid(
                    logger, request.PipelineName, "delayedStart", string.Join("; ", problems.Select(problem => problem.Message))));
            }
        }

        return Result<PipelineRunCap>.Succeeded(new PipelineRunCap(string.Concat("pipeline/", request.PipelineId), graph.MaxParallelRuns, behavior.RefusesWhenFull, delay));
    }
}
