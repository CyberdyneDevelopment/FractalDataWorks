using Fdw.MessageLogging;
using Fdw.Messages;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Logging;

/// <summary>MessageLogging for <see cref="MainDataGatewayProvider"/>.</summary>
/// <typeparam name="T">The class that logs.</typeparam>
[MessageLoggingTypeCode("FDW")]
public static partial class DataGatewayProviderLog<T>
{
    /// <summary>Nothing registered a way to reach the gateway.</summary>
    /// <param name="logger">The logger.</param>
    /// <returns>The logged message.</returns>
    [MessageLogging(EventId = 61033, Level = LogLevel.Error,
        Message = "No data gateway was supplied to the provider, so nothing can read the data plane.")]
    public static partial IGenericMessage NoGatewaySupplied(ILogger<T> logger);

    /// <summary>The gateway the factory built has no mode for the host's own services.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="gatewayType">The type of the gateway.</param>
    /// <returns>The logged message.</returns>
    [MessageLogging(EventId = 61053, Level = LogLevel.Error,
        Message = "The data gateway {gatewayType} does not implement IHostServiceGateway, so it cannot serve the host's own services on a store the host declares.")]
    public static partial IGenericMessage HostServicesNotServed(ILogger<T> logger, string gatewayType);

    /// <summary>A command arrived with no address to route it by.</summary>
    /// <param name="logger">The logger.</param>
    /// <returns>The logged message.</returns>
    [MessageLogging(EventId = 61034, Level = LogLevel.Error,
        Message = "A data gateway routes by DataStoreTarget or DataSetTarget. A bare command carries "
                + "no address, so there is nothing to route it to.")]
    public static partial IGenericMessage CommandCarriesNoAddress(ILogger<T> logger);

    /// <summary>The factory was asked to build a gateway from configuration that is not its own.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="actualType">The configuration type that arrived instead.</param>
    /// <returns>The logged message.</returns>
    [MessageLogging(EventId = 61035, Level = LogLevel.Error,
        Message = "DataGatewayFactory builds a gateway from MainDataGatewayConfiguration; {actualType} is not that.")]
    public static partial IGenericMessage ConfigurationTypeMismatch(ILogger<T> logger, string actualType);
}
