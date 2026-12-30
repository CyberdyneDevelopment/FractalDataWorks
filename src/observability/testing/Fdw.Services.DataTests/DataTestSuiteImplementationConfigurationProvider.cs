using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.DataTests.Configuration;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.DataTests;

/// <summary>Supplies the implementation rows of data test suites.</summary>
public sealed class DataTestSuiteImplementationConfigurationProvider
    : ImplementationProviderBase<DataTestSuiteImplementationConfiguration, IDataTestSuiteImplementationConfiguration>,
      IDataTestSuiteImplementationConfigurationProvider
{
    /// <summary>Initializes a new instance of the <see cref="DataTestSuiteImplementationConfigurationProvider"/> class.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the configuration store.</param>
    /// <param name="dataStoreName">The connection the rows are read from and written to.</param>
    /// <param name="pathName">The schema the rows live in.</param>
    /// <param name="containerName">The container the rows live in.</param>
    public DataTestSuiteImplementationConfigurationProvider(
        ILogger<DataTestSuiteImplementationConfigurationProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
    }
}
