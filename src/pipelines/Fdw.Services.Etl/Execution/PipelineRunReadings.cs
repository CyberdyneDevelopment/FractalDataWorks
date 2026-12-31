using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Pipelines.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// What the start of a run reads once and every part of the start uses: its pipeline and, when the run was queued with them, the run limits. A run that starts as soon as it is admitted
/// reads neither again.
/// </summary>
internal sealed class PipelineRunReadings
{
    // A run that waited for its turn or its claim longer than this reads its pipeline again, so it does not start with a configuration that was changed while it waited.
    private static readonly TimeSpan Fresh = TimeSpan.FromSeconds(5);

    private readonly TimeProvider _clock;
    private readonly long _readAt;

    private PipelineRunReadings(Result<IPipelineImplementationConfiguration> pipeline, PipelineRunLimitValues? limits, TimeProvider clock, long readAt)
    {
        Pipeline = pipeline;
        Limits = limits;
        _clock = clock;
        _readAt = readAt;
    }

    /// <summary>Gets the read of the run's pipeline: whole, without the members other domains fill.</summary>
    public Result<IPipelineImplementationConfiguration> Pipeline { get; }

    /// <summary>Gets the run limits, or <see langword="null"/> when they were not read with the pipeline.</summary>
    public PipelineRunLimitValues? Limits { get; }

    /// <summary>Gets whether the readings are recent enough to start a run with.</summary>
    public bool AreFresh => _clock.GetElapsedTime(_readAt) <= Fresh;

    /// <summary>Gets the pipeline's configuration, or <see langword="null"/> when it could not be read or is not recent enough.</summary>
    public IPipelineImplementationConfiguration? FreshPipeline => AreFresh && Pipeline.HasSucceeded(out var configuration) ? configuration : null;

    /// <summary>Reads a run's pipeline.</summary>
    /// <param name="services">The run's scope.</param>
    /// <param name="pipelineId">The pipeline.</param>
    /// <param name="limits">The limits read for the run, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The readings; a pipeline that could not be read is in them as that failure.</returns>
    public static async Task<PipelineRunReadings> Read(IServiceProvider services, Guid pipelineId, PipelineRunLimitValues? limits, CancellationToken cancellationToken)
    {
        var clock = services.GetService<TimeProvider>() is { } registered ? registered : TimeProvider.System;
        var readAt = clock.GetTimestamp();
        var pipeline = await services.GetRequiredService<IPipelineConfigurationProvider>()
            .Get(pipelineId, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        return new PipelineRunReadings(pipeline, limits, clock, readAt);
    }
}
