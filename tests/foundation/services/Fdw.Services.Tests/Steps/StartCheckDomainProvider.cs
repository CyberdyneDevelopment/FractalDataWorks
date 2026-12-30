using Fdw.Configuration;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Tests.Steps;

/// <summary>A domain provider of one contract, for ChildCommandsAtStart.feature: it attaches implementation providers the way every domain does.</summary>
/// <typeparam name="TContract">The implementation contract the domain holds.</typeparam>
public sealed class StartCheckDomainProvider<TContract> : DomainConfigurationProviderBase<TContract>
    where TContract : IImplementationConfiguration
{
    /// <summary>Initializes a new instance of the <see cref="StartCheckDomainProvider{TContract}"/> class.</summary>
    /// <param name="gateways">The gateways; attaching a provider reads none.</param>
    public StartCheckDomainProvider(IConfigurationGatewayProvider gateways)
        : base(NullLogger<DomainConfigurationProviderBase<TContract>>.Instance, gateways, "PlatformConfiguration", "startcheck", "StartCheck")
    {
    }
}
