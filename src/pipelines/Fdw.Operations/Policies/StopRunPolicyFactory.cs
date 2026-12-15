using Fdw.Operations.Abstractions.Evaluations;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Policies;

/// <summary>Builds StopRun policies (FDW-9493). Scoped: the services a policy acts through are the caller's.</summary>
public sealed class StopRunPolicyFactory : PolicyFactoryBase<StopRunPolicy, StopRunPolicyConfiguration>
{
    private readonly IRunStopper? _stopper;

    /// <summary>Initializes a new instance of the <see cref="StopRunPolicyFactory"/> class.</summary>
    /// <param name="logger">The logger the factory and its policies write to.</param>
    /// <param name="stopper">What the policy acts through, when the host registered it.</param>
    public StopRunPolicyFactory(ILogger<StopRunPolicyFactory> logger, IRunStopper? stopper = null)
        : base(logger)
    {
        _stopper = stopper;
    }

    /// <inheritdoc/>
    protected override StopRunPolicy Build(StopRunPolicyConfiguration configuration) => new(configuration, _stopper, Logger);
}
