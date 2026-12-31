using System.Globalization;
using Fdw.Results;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Pipelines.Runs;

/// <summary>The refusal of a run of a pipeline that is turned off (FDW-11088).</summary>
public static class DisabledPipelineStart
{
    /// <summary>Gets the refusal of a run of the pipeline.</summary>
    /// <typeparam name="TOwner">The class that logs.</typeparam>
    /// <param name="pipeline">The pipeline, as read.</param>
    /// <param name="testRowsPerSource">The rows a trial run reads from each source; null when the run is not a trial.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The refusal, or null when the run may go on: the pipeline is on, cannot be turned off, or the run is a trial.</returns>
    [ReturnsResultCodes(20835)]
    public static Result? Refusal<TOwner>(IPipelineImplementationConfiguration pipeline, int? testRowsPerSource, ILogger<TOwner> logger)
    {
        if (testRowsPerSource is not null || pipeline is not IFailureRuleDisabledPipeline { IsEnabled: false } off)
            return null;

        return Failure.From(PipelineRunsLog<TOwner>.PipelineTurnedOff(
            logger,
            pipeline.Name,
            off.DisabledByFailureRuleAt is { } at
                ? string.Create(CultureInfo.InvariantCulture, $"the failure rule turned it off at {at:u} after the run '{off.DisabledByFailureRuleRunId}'")
                : "a person turned it off"));
    }
}
