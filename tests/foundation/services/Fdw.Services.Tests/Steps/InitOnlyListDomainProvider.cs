using Fdw.Configuration;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Tests.Steps;

/// <summary>A domain whose record lists a field, for the check of what a read and a save set on the types (InitOnlyAtStart.feature, FDW-8590).</summary>
public sealed class InitOnlyListDomainProvider : DomainConfigurationProviderBase<IImplementationConfiguration, InitOnlyListDomainRecord>
{
    /// <summary>Initializes a new instance of the <see cref="InitOnlyListDomainProvider"/> class.</summary>
    /// <param name="gateways">The gateways; attaching a provider reads none.</param>
    public InitOnlyListDomainProvider(IConfigurationGatewayProvider gateways)
        : base(NullLogger<DomainConfigurationProviderBase<IImplementationConfiguration, InitOnlyListDomainRecord>>.Instance, gateways, "PlatformConfiguration", "startcheck", "InitOnlyList")
    {
    }
}
