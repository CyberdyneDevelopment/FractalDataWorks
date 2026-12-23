using Fdw.Services.Apps.Configuration;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Apps;

/// <summary>Supplies the implementation rows of apps: one table, whatever the app's type.</summary>
public sealed class AppImplementationConfigurationProvider
    : ImplementationProviderBase<AppImplementationConfiguration, IAppImplementationConfiguration>,
      IAppImplementationConfigurationProvider
{
    /// <summary>Initializes a new instance of the <see cref="AppImplementationConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection the rows are read from and written to.</param>
    /// <param name="pathName">The schema the rows live in.</param>
    /// <param name="containerName">The container the rows live in.</param>
    public AppImplementationConfigurationProvider(
        ILogger<AppImplementationConfigurationProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
    }
}
