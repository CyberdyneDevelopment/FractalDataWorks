using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Runs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Execution;

/// <summary>Refuses a waiting run whose pipeline has been turned off (FDW-11088).</summary>
internal static class PipelineRunOffCheck
{
    /// <summary>Judges the run as it begins to execute.</summary>
    /// <typeparam name="T">The class that logs.</typeparam>
    /// <param name="services">The run's scope.</param>
    /// <param name="request">The run.</param>
    /// <param name="read">The pipeline when it was read recently enough, otherwise null.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The pipeline as it was judged, or the refusal.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<RunContentRead>> Judge<T>(
        IServiceProvider services, PipelineExecutionRequest request, IPipelineImplementationConfiguration? read, ILogger<T> logger,
        CancellationToken cancellationToken = default)
    {
        if (request.TestRowsPerSource is not null)
        {
            return Result<RunContentRead>.Succeeded(new RunContentRead(read));
        }

        var configuration = read;
        if (configuration is null)
        {
            var stored = (await services.GetRequiredService<IPipelineConfigurationProvider>()
                    .Get(request.PipelineId, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false))
                .NoValueWhenMissing();
            if (!stored.HasSucceeded(out configuration))
            {
                return stored.PassUp<RunContentRead>();
            }
        }

        // A pipeline that is not there is refused where it is built.
        return configuration is not null && DisabledPipelineStart.Refusal(configuration, request.TestRowsPerSource, logger) is { } turnedOff
            ? turnedOff.PassUp<RunContentRead>()
            : Result<RunContentRead>.Succeeded(new RunContentRead(configuration));
    }
}
