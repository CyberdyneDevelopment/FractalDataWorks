using Fdw.Aegis.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Aegis;

/// <summary>Supplies the AegisCommand configuration.</summary>
[NotLimitedToTenant("The table has no tenant column.")]
public sealed class AegisCommandConfigurationProvider
    : DomainConfigurationProviderBase<IApprovalPolicyConfiguration>,
      IAegisCommandConfigurationProvider
{
    /// <summary>Initializes a new instance of the <see cref="AegisCommandConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from and written to.</param>
    /// <param name="pathName">The schema its rows live in -- passed by its registration.</param>
    /// <param name="containerName">The container its rows live in -- passed by its registration.</param>
    public AegisCommandConfigurationProvider(
        ILogger<AegisCommandConfigurationProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
    }
}
