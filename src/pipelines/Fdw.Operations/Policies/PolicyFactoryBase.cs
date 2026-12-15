using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Fdw.Services;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Policies;

/// <summary>
/// The base of a policy type's factory (FDW-9493): a configuration of another type is refused by <see cref="ServiceFactoryBase{TService, TConfiguration}"/>, and the built policy is logged at Debug.
/// </summary>
/// <typeparam name="TPolicy">The policy the factory builds.</typeparam>
/// <typeparam name="TConfiguration">The configuration of the policy type.</typeparam>
public abstract class PolicyFactoryBase<TPolicy, TConfiguration> : ServiceFactoryBase<TPolicy, TConfiguration>, IPolicyFactory<TPolicy, TConfiguration>
    where TPolicy : IPolicy<IEvaluationSubject>
    where TConfiguration : IPolicyImplementationConfiguration
{
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="PolicyFactoryBase{TPolicy, TConfiguration}"/> class.</summary>
    /// <param name="logger">The logger the factory writes to.</param>
    protected PolicyFactoryBase(ILogger logger)
        : base(logger)
    {
        _logger = logger;
    }

    /// <summary>Gets the logger the built policy writes to.</summary>
    protected ILogger Logger => _logger;

    /// <inheritdoc/>
    public override IGenericResult<TPolicy> Create(TConfiguration configuration)
    {
        var built = Build(configuration);
        PolicyLog.PolicyBuilt(_logger, configuration.Implementation, configuration.Name, configuration.Id);
        return GenericResult<TPolicy>.Success(built);
    }

    /// <summary>Builds the policy.</summary>
    /// <param name="configuration">The policy's configuration.</param>
    /// <returns>The policy.</returns>
    protected abstract TPolicy Build(TConfiguration configuration);
}
