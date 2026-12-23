using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Tests.Configuration;

/// <summary>A domain provider whose record carries a slug (FDW-9992).</summary>
internal sealed class SluggedDomainProvider(IConfigurationGatewayProvider gateways)
    : DomainConfigurationProviderBase<ITestDualConfigImplementationConfiguration, SluggedDomainRecord>(
        NullLogger<DomainConfigurationProviderBase<ITestDualConfigImplementationConfiguration, SluggedDomainRecord>>.Instance,
        gateways,
        "PlatformConfiguration",
        "pipe",
        "TestRootDomain")
{
    /// <summary>Whether a member answers to the text.</summary>
    /// <param name="nameOrSlug">The name or the slug.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Whether one is there.</returns>
    public Task<IGenericResult<bool>> Has(string nameOrSlug, CancellationToken cancellationToken) => HasDomainRow(nameOrSlug, cancellationToken);
}
