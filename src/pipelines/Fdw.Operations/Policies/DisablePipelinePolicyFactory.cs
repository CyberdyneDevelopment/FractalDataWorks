using Fdw.Operations.Abstractions.Evaluations;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Policies;

/// <summary>Builds DisablePipeline policies (FDW-9493). Scoped: the services a policy acts through are the caller's.</summary>
public sealed class DisablePipelinePolicyFactory : PolicyFactoryBase<DisablePipelinePolicy, DisablePipelinePolicyConfiguration>
{
    private readonly IPipelineDisabler? _disabler;

    /// <summary>Initializes a new instance of the <see cref="DisablePipelinePolicyFactory"/> class.</summary>
    /// <param name="logger">The logger the factory and its policies write to.</param>
    /// <param name="disabler">What the policy acts through, when the host registered it.</param>
    public DisablePipelinePolicyFactory(ILogger<DisablePipelinePolicyFactory> logger, IPipelineDisabler? disabler = null)
        : base(logger)
    {
        _disabler = disabler;
    }

    /// <inheritdoc/>
    protected override DisablePipelinePolicy Build(DisablePipelinePolicyConfiguration configuration) => new(configuration, _disabler, Logger);
}
