using Fdw.Configuration;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Tests.Steps;

/// <summary>The implementation provider of <see cref="OrphanListConfiguration"/>, whose child list has no save command (ChildCommandsAtStart.feature).</summary>
public sealed class OrphanListConfigurationProvider : ImplementationProviderBase<OrphanListConfiguration, IImplementationConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="OrphanListConfigurationProvider"/> class.</summary>
    /// <param name="gateways">The gateways; attaching the provider reads none.</param>
    public OrphanListConfigurationProvider(IConfigurationGatewayProvider gateways)
        : base(NullLogger<ImplementationProviderBase<OrphanListConfiguration, IImplementationConfiguration>>.Instance, gateways, "PlatformConfiguration", "startcheck", "OrphanList")
    {
    }
}
