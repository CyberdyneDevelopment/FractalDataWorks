using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Configuration;
using Fdw.Services.Pipelines;
using Fdw.Services.Pipelines.Abstractions;
using Fdw.Services.Pipelines.Abstractions.Content;
using Fdw.Services.Pipelines.Abstractions.Rights;
using Microsoft.Extensions.DependencyInjection;

namespace Fdw.Services.Etl.Rights;

/// <summary>What a holder starts, read in the holder's tenant.</summary>
internal static class RunRightsHolderClosure
{
    // A holder whose pipeline is gone, or takes a person, runs nothing.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<PipelineClosure>> Of(
        IServiceProvider services, IAuthenticationContextAccessor authentication, RunRightsHolder holder, CancellationToken cancellationToken)
    {
        using var tenant = holder.TenantId is { } id
            ? new SystemAuthenticationContextScope(authentication, id)
            : new SystemAuthenticationContextScope(authentication);

        var read = (await services.GetRequiredService<IPipelineConfigurationProvider>()
                .Get(holder.PipelineId, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false))
            .NoValueWhenMissing();
        if (!read.HasSucceeded(out var pipeline)) return read.PassUp<PipelineClosure>();

        return pipeline is null || PipelineTypes.ByName(pipeline.Implementation).RequiresPerson
            ? Result<PipelineClosure>.Succeeded(new PipelineClosure([], []))
            : await services.GetRequiredService<IPipelineClosures>().Of(pipeline, cancellationToken).ConfigureAwait(false);
    }
}
