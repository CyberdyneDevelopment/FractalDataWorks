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
    private readonly ILogger<PolicyFactoryBase<TPolicy, TConfiguration>> _logger;

    /// <summary>Initializes a new instance of the <see cref="PolicyFactoryBase{TPolicy, TConfiguration}"/> class.</summary>
    /// <param name="logger">The logger the factory writes to.</param>
    protected PolicyFactoryBase(ILogger<PolicyFactoryBase<TPolicy, TConfiguration>> logger)
        : base(logger)
    {
        _logger = logger;
    }

    /// <summary>Gets the logger the built policy writes to.</summary>
    protected ILogger Logger => _logger;

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override Result<TPolicy> Create(TConfiguration configuration)
    {
        var built = Build(configuration);
        PolicyLog<PolicyFactoryBase<TPolicy, TConfiguration>>.PolicyBuilt(_logger, configuration.Implementation, configuration.Name, configuration.Id);
        return Result<TPolicy>.Succeeded(built);
    }

    /// <summary>Builds the policy.</summary>
    /// <param name="configuration">The policy's configuration.</param>
    /// <returns>The policy.</returns>
    protected abstract TPolicy Build(TConfiguration configuration);
}
