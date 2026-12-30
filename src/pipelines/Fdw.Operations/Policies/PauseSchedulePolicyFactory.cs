using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Abstractions.Evaluations;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Policies;

/// <summary>Builds PauseSchedule policies (FDW-9493). Scoped: the services a policy acts through are the caller's.</summary>
public sealed class PauseSchedulePolicyFactory : PolicyFactoryBase<PauseSchedulePolicy, PauseSchedulePolicyConfiguration>
{
    private readonly ISchedulePauser? _pauser;
    private readonly IPolicyHolds? _holds;

    /// <summary>Initializes a new instance of the <see cref="PauseSchedulePolicyFactory"/> class.</summary>
    /// <param name="logger">The logger the factory and its policies write to.</param>
    /// <param name="pauser">What the policy acts through, when the host registered it.</param>
    /// <param name="holds">What the policy acts through, when the host registered it.</param>
    public PauseSchedulePolicyFactory(ILogger<PauseSchedulePolicyFactory> logger, ISchedulePauser? pauser = null, IPolicyHolds? holds = null)
        : base(logger)
    {
        _pauser = pauser;
        _holds = holds;
    }

    /// <inheritdoc/>
    protected override PauseSchedulePolicy Build(PauseSchedulePolicyConfiguration configuration) => new(configuration, _pauser, _holds, Logger);
}
