using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Hosts.Abstractions;
using Fdw.Services.Hosts.Configuration;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Hosts;

/// <summary>Supplies the Host implementation of the PipelineRuns domain's own configuration.</summary>
public sealed class HostPipelineRunsConfigurationProvider
    : ImplementationProviderBase<HostPipelineRunsConfiguration, IPipelineRunsImplementationConfiguration>,
      IHostPipelineRunsConfigurationProvider
{
    /// <summary>Initializes a new instance of the <see cref="HostPipelineRunsConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The store this provider's rows live in -- passed by its registration.</param>
    /// <param name="pathName">The schema its rows live in -- passed by its registration.</param>
    /// <param name="containerName">The container its rows live in -- passed by its registration.</param>
    public HostPipelineRunsConfigurationProvider(
        ILogger<HostPipelineRunsConfigurationProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
    }
}
