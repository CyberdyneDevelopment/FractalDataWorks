using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Pipelines.Clients.Abstractions;
using Fdw.Services.Pipelines.Clients.Configuration;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Pipelines.Clients.Providers;

/// <summary>Reads pipe.PipelineJobDispatchConfiguration rows for the PipelineJobDispatch domain.</summary>
public sealed class PipelineJobDispatchImplementationConfigurationProvider
    : ImplementationProviderBase<PipelineJobDispatchConfiguration, IPipelineJobDispatchImplementationConfiguration>,
      IPipelineJobDispatchImplementationConfigurationProvider
{
    /// <summary>Initializes a new instance of the <see cref="PipelineJobDispatchImplementationConfigurationProvider"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="gatewayProvider">The configuration gateway provider.</param>
    /// <param name="dataStoreName">The data store holding the implementation table.</param>
    /// <param name="pathName">The path holding the implementation table.</param>
    /// <param name="containerName">The implementation table.</param>
    public PipelineJobDispatchImplementationConfigurationProvider(
        ILogger<PipelineJobDispatchImplementationConfigurationProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
    }
}
