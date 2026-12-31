using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Etl.Abstractions.Execution;
using Fdw.Services.Etl.Content;
using Fdw.Services.Etl.Logging;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Abstractions.Content;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Etl.Execution;

/// <summary>
/// Compares what a run is about to run with what it was started with (FDW-11040): a run that carries a person or roles runs only the pipelines it was given them for,
/// unchanged. The transformations are compared again where the run reads them.
/// </summary>
internal static class PipelineRunContentCheck
{
    /// <summary>Judges a run before its pipeline is built.</summary>
    /// <typeparam name="T">The class that logs.</typeparam>
    /// <param name="services">The run's scope.</param>
    /// <param name="runAs">The identity the run acts as, whose view what the pipeline starts is read in.</param>
    /// <param name="request">The run.</param>
    /// <param name="read">The pipeline as the run's start read it, or null when it is to be read.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The read to build the pipeline from.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<RunContentRead>> Judge<T>(
        IServiceProvider services, IAuthenticationContext runAs, PipelineExecutionRequest request, IPipelineImplementationConfiguration? read, ILogger<T> logger,
        CancellationToken cancellationToken = default)
    {
        if (request.RunRoles.Count == 0 && request.PersonId is null)
        {
            return Result<RunContentRead>.Succeeded(new RunContentRead(read));
        }

        if (request.Content is not { } started || services.GetService<IPipelineClosures>() is not { } closures)
        {
            return Failure.From(PipelineContentLog<T>.RunContentNotRecorded(logger, request.PipelineName));
        }

        var configuration = read;
        if (configuration is null)
        {
            var stored = await services.GetRequiredService<IPipelineConfigurationProvider>()
                .Get(request.PipelineId, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
            if (!stored.HasSucceeded(out configuration) || configuration is null)
            {
                return stored.PassUp<RunContentRead>();
            }
        }

        var closure = await ReadAs(services, runAs, closures, configuration, cancellationToken).ConfigureAwait(false);
        if (!closure.HasSucceeded(out var closureValue) || closureValue is not { } now)
        {
            return closure.PassUp<RunContentRead>();
        }

        var kept = new RunContentList(started);
        return now.Content.FirstOrDefault(entry => !kept.Holds(entry)) is { } changed
            ? Failure.From(PipelineContentLog<T>.RunContentChanged(logger, request.PipelineName, changed.Kind, changed.Name))
            : Result<RunContentRead>.Succeeded(new RunContentRead(configuration));
    }

    // Read as the run, not as its bookkeeping: what a pipeline starts is found by name, and a name is looked up in the run's own view, as at its start.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private static async Task<Result<PipelineClosure>> ReadAs(
        IServiceProvider services, IAuthenticationContext runAs, IPipelineClosures closures, IPipelineImplementationConfiguration pipeline, CancellationToken cancellationToken)
    {
        var accessor = services.GetRequiredService<IAuthenticationContextAccessor>();
        var bookkeeping = accessor.Current;
        accessor.Current = runAs;
        try
        {
            return await closures.Of(pipeline, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            accessor.Current = bookkeeping;
        }
    }
}
