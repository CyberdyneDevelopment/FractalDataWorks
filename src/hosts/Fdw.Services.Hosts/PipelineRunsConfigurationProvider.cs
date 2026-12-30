using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Hosts.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Hosts;

/// <summary>Supplies the PipelineRuns configuration.</summary>
[NotLimitedToTenant("The server has one set of these for all tenants.")]
public sealed class PipelineRunsConfigurationProvider
    : DomainConfigurationProviderBase<IPipelineRunsImplementationConfiguration>,
      IPipelineRunsConfigurationProvider
{
    /// <summary>Initializes a new instance of the <see cref="PipelineRunsConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from and written to.</param>
    /// <param name="pathName">The schema its rows live in -- passed by its registration.</param>
    /// <param name="containerName">The container its rows live in -- passed by its registration.</param>
    public PipelineRunsConfigurationProvider(
        ILogger<PipelineRunsConfigurationProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<bool>> HasRow(string hostName, CancellationToken cancellationToken = default)
        => HasDomainRow(hostName, cancellationToken);
}
