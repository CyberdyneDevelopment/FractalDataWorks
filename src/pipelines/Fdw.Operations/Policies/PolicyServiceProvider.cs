using Fdw.Operations.Abstractions.Policies;
using Fdw.Services;
using Fdw.Services.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Operations.Policies;

/// <summary>The policy domain's service provider (FDW-9493), shaped like the notification domain's.</summary>
public sealed class PolicyServiceProvider
    : DomainServiceProviderBase<
        IPolicy<IEvaluationSubject>,
        IPolicyImplementationConfiguration,
        IPolicyFactory<IPolicy<IEvaluationSubject>, IPolicyImplementationConfiguration>,
        IPolicyConfigurationProvider>,
      IPolicyServiceProvider
{
    /// <summary>Initializes a new instance of the <see cref="PolicyServiceProvider"/> class.</summary>
    /// <param name="logger">The logger.</param>
    public PolicyServiceProvider(ILogger<PolicyServiceProvider> logger)
        : base(logger ?? NullLogger<PolicyServiceProvider>.Instance)
    {
    }

    /// <inheritdoc/>
    protected override ConfigurationReadOptions ReadOptions => ConfigurationReadOptions.WithoutFilledMembers;
}
