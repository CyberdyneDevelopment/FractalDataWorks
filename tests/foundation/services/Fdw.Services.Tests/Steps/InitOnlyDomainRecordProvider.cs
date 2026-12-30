using Fdw.Configuration;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Tests.Steps;

/// <summary>A domain whose record has an init-only property (InitOnlyAtStart.feature, FDW-8590).</summary>
public sealed class InitOnlyDomainRecordProvider : DomainConfigurationProviderBase<IImplementationConfiguration, InitOnlyDomainRecord>
{
    /// <summary>Initializes a new instance of the <see cref="InitOnlyDomainRecordProvider"/> class.</summary>
    /// <param name="gateways">The gateways; attaching a provider reads none.</param>
    public InitOnlyDomainRecordProvider(IConfigurationGatewayProvider gateways)
        : base(NullLogger<DomainConfigurationProviderBase<IImplementationConfiguration, InitOnlyDomainRecord>>.Instance, gateways, "PlatformConfiguration", "startcheck", "InitOnlyDomain")
    {
    }
}
