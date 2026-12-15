
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Policies;

/// <summary>Builds Continue policies (FDW-9493). Scoped: the services a policy acts through are the caller's.</summary>
public sealed class ContinuePolicyFactory : PolicyFactoryBase<ContinuePolicy, ContinuePolicyConfiguration>
{


    /// <summary>Initializes a new instance of the <see cref="ContinuePolicyFactory"/> class.</summary>
    /// <param name="logger">The logger the factory and its policies write to.</param>
    public ContinuePolicyFactory(ILogger<ContinuePolicyFactory> logger)
        : base(logger)
    {

    }

    /// <inheritdoc/>
    protected override ContinuePolicy Build(ContinuePolicyConfiguration configuration) => new(configuration, Logger);
}
