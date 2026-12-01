using System;
using Fdw.Results;
using Fdw.Services.Etl.Abstractions.Evaluations;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Evaluations;

/// <summary>
/// Chooses the owner whose attached evaluations apply to a run (FDW-3161, FDW-3975): the schedule's level when it does not inherit, else the pipeline's, else the server's.
/// The mode of the owner chosen says whether its attached evaluations apply (Own) or none do (None).
/// </summary>
public static class WaitEvaluationResolver
{
    /// <summary>Chooses the owner.</summary>
    /// <param name="server">What the server states; it has no level above it, so it does not inherit.</param>
    /// <param name="pipeline">What the run's pipeline states.</param>
    /// <param name="schedule">What the run's schedule states, or <see langword="null"/> for a run no schedule started.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The level of the owner chosen; a failure when the server inherits.</returns>
    public static IGenericResult<WaitEvaluationLayer> Owner(WaitEvaluationLayer server, WaitEvaluationLayer pipeline, WaitEvaluationLayer? schedule, ILogger logger)
    {
        if (server.Mode.InheritsFromParent)
        {
            return GenericResult<WaitEvaluationLayer>.Failure(WaitEvaluationLog.ServerInherits(logger, server.Mode.Name));
        }

        if (schedule is not null && !schedule.Mode.InheritsFromParent)
        {
            return GenericResult<WaitEvaluationLayer>.Success(schedule);
        }

        return GenericResult<WaitEvaluationLayer>.Success(pipeline.Mode.InheritsFromParent ? server : pipeline);
    }
}
