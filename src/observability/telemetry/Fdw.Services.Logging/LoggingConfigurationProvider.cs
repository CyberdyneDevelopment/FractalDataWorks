using Fdw.Configuration;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Logging.Abstractions;
using Fdw.Services.Logging.Commands;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Logging;

/// <summary>Supplies the Logging configuration.</summary>
[NotLimitedToTenant("The table has no tenant column.")]
public sealed class LoggingConfigurationProvider
    : DomainConfigurationProviderBase<ILoggingImplementationConfiguration>,
      ILoggingConfigurationProvider
{
    /// <summary>Initializes a new instance of the <see cref="LoggingConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection this domain's configuration rows are read from and written to.</param>
    /// <param name="pathName">The schema its rows live in -- passed by its registration.</param>
    /// <param name="containerName">The container its rows live in -- passed by its registration.</param>
    public LoggingConfigurationProvider(
        ILogger<LoggingConfigurationProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
    }
}
