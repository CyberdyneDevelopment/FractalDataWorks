using Fdw.Configuration;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Tests.Steps;

/// <summary>The implementation provider of <see cref="InitOnlyListConfiguration"/> (InitOnlyAtStart.feature, FDW-8590).</summary>
public sealed class InitOnlyListConfigurationProvider : ImplementationProviderBase<InitOnlyListConfiguration, IImplementationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="InitOnlyListConfigurationProvider"/> class.</summary>
    /// <param name="gateways">The gateways; attaching the provider reads none.</param>
    public InitOnlyListConfigurationProvider(IConfigurationGatewayProvider gateways)
        : base(NullLogger<ImplementationProviderBase<InitOnlyListConfiguration, IImplementationConfiguration>>.Instance, gateways, "PlatformConfiguration", "startcheck", "InitOnlyList")
    {
    }
}
