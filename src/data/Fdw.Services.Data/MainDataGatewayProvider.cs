using System;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data;

/// <summary>Hands out the data gateway this framework ships.</summary>
/// <remarks>
/// Why this is safe to register singleton: it holds no gateway. Every ask calls
/// <see cref="IDataGatewayFactory"/>, which builds a fresh <see cref="IDataGateway"/> on every
/// call — nothing here is ever captured across asks, so there is nothing to be captive.
/// </remarks>
public sealed class MainDataGatewayProvider : IDataGatewayProvider
{
    private readonly IDataGatewayFactory _factory;
    private readonly MainDataGatewayConfiguration _configuration;
    private readonly ILogger<MainDataGatewayProvider> _logger;

    /// <summary>Initializes a new instance of the <see cref="MainDataGatewayProvider"/> class.</summary>
    /// <param name="factory">Builds a fresh gateway on every ask.</param>
    /// <param name="configuration">The row this framework's own implementation reads.</param>
    /// <param name="logger">The logger for this provider.</param>
    public MainDataGatewayProvider(
        IDataGatewayFactory factory,
        MainDataGatewayConfiguration configuration,
        ILogger<MainDataGatewayProvider>? logger = null)
    {
        _factory = factory;
        _configuration = configuration;
        _logger = logger ?? NullLogger<MainDataGatewayProvider>.Instance;
    }

    /// <inheritdoc />
    /// <remarks>
    /// One implementation is registered today, so any name reaches it. <see cref="DataGatewayNames.HostServices"/> hands it
    /// out in the mode of the host's own services (FDW-10431).
    /// </remarks>
    public IDataGateway ByName(string name)
    {
        var result = _factory.Create<IDataGateway>(_configuration);
        if (!result.HasSucceeded(out var gateway) || gateway is null)
        {
            throw new InvalidOperationException(
                DataGatewayProviderLog<MainDataGatewayProvider>.NoGatewaySupplied(_logger).Message, new UnsuccessfulResultException(result.PassUp()));
        }

        if (!string.Equals(name, DataGatewayNames.HostServices, StringComparison.Ordinal))
            return gateway;

        return gateway is IHostServiceGateway serving
            ? serving.ForHostServices()
            : throw new InvalidOperationException(DataGatewayProviderLog<MainDataGatewayProvider>.HostServicesNotServed(_logger, gateway.GetType().Name).Message);
    }
}
