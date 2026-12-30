using Fdw.Services.Abstractions;
using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Pipelines.Abstractions;
using Microsoft.Extensions.DependencyInjection;

namespace Fdw.Services.Etl.Execution.AtOnceRecovery;

/// <summary>Reads the half-done rule a pipeline states, through the pipeline domain's provider, as the tenant of the run (FDW-6986).</summary>
internal sealed class PipelineHalfDonePipelines : IHalfDonePipelines
{
    private readonly IServiceScopeFactory _scopes;

    /// <summary>Initializes a new instance of the <see cref="PipelineHalfDonePipelines"/> class.</summary>
    /// <param name="scopes">Gives each call a scope of its own.</param>
    public PipelineHalfDonePipelines(IServiceScopeFactory scopes)
    {
        _scopes = scopes;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<HalfDonePipeline?>> RuleOf(Guid tenantId, Guid pipelineId, CancellationToken cancellationToken = default)
    {
        var scope = _scopes.CreateAsyncScope();
        await using (scope.ConfigureAwait(false))
        {
            var accessor = scope.ServiceProvider.GetRequiredService<IAuthenticationContextAccessor>();
            if (accessor.Current is null)
            {
                accessor.Current = new SystemAuthenticationContext(tenantId);
            }

            var found = await scope.ServiceProvider.GetRequiredService<IPipelineConfigurationProvider>().Get(pipelineId, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
            if (!found.HasSucceeded(out var foundValue))
                return found.PassUp<HalfDonePipeline?>();

            return foundValue is { } pipeline
                ? Result<HalfDonePipeline?>.Succeeded(new HalfDonePipeline((pipeline as IHalfDoneRulePipelineConfiguration)?.HalfDoneRule))
                : Result<HalfDonePipeline?>.NoValue();
        }
    }
}
