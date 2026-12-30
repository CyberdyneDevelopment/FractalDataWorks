using Fdw.Operations.Abstractions.Policies;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Policies;

/// <summary>Builds HoldNewRuns policies (FDW-9493). Scoped: the services a policy acts through are the caller's.</summary>
public sealed class HoldNewRunsPolicyFactory : PolicyFactoryBase<HoldNewRunsPolicy, HoldNewRunsPolicyConfiguration>
{
    private readonly IPolicyHolds? _holds;

    /// <summary>Initializes a new instance of the <see cref="HoldNewRunsPolicyFactory"/> class.</summary>
    /// <param name="logger">The logger the factory and its policies write to.</param>
    /// <param name="holds">What the policy acts through, when the host registered it.</param>
    public HoldNewRunsPolicyFactory(ILogger<HoldNewRunsPolicyFactory> logger, IPolicyHolds? holds = null)
        : base(logger)
    {
        _holds = holds;
    }

    /// <inheritdoc/>
    protected override HoldNewRunsPolicy Build(HoldNewRunsPolicyConfiguration configuration) => new(configuration, _holds, Logger);
}
