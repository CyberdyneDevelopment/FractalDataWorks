using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Multitenancy;

/// <summary>Supplies the multitenancy implementation this deployment runs.</summary>
[NotLimitedToTenant("The server has one set of these for all tenants.")]
public sealed class MultitenancyConfigurationProvider
    : DomainConfigurationProviderBase<IMultitenancyImplementationConfiguration>,
      IMultitenancyConfigurationProvider
{
    /// <summary>Initializes a new instance of the <see cref="MultitenancyConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from and written to.</param>
    /// <param name="pathName">The schema its rows live in -- passed by its registration.</param>
    /// <param name="containerName">The container its rows live in -- passed by its registration.</param>
    public MultitenancyConfigurationProvider(
        ILogger<MultitenancyConfigurationProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
    }
}
