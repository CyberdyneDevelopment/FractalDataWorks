using Fdw.Operations.Abstractions.Evaluations;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Policies;

/// <summary>Builds DisableConnection policies (FDW-9493). Scoped: the services a policy acts through are the caller's.</summary>
public sealed class DisableConnectionPolicyFactory : PolicyFactoryBase<DisableConnectionPolicy, DisableConnectionPolicyConfiguration>
{
    private readonly IConnectionDisabler? _disabler;

    /// <summary>Initializes a new instance of the <see cref="DisableConnectionPolicyFactory"/> class.</summary>
    /// <param name="logger">The logger the factory and its policies write to.</param>
    /// <param name="disabler">What the policy acts through, when the host registered it.</param>
    public DisableConnectionPolicyFactory(ILogger<DisableConnectionPolicyFactory> logger, IConnectionDisabler? disabler = null)
        : base(logger)
    {
        _disabler = disabler;
    }

    /// <inheritdoc/>
    protected override DisableConnectionPolicy Build(DisableConnectionPolicyConfiguration configuration) => new(configuration, _disabler, Logger);
}
