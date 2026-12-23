using System;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy.Configuration;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Multitenancy;

/// <summary>Supplies one tenant implementation's own configuration, read from that implementation's table (FDW-9986).</summary>
/// <typeparam name="TConfiguration">The implementation's configuration: Global, Normal or System.</typeparam>
public sealed class TenantImplementationConfigurationProvider<TConfiguration>
    : ImplementationProviderBase<TConfiguration, ITenantImplementationConfiguration>
    where TConfiguration : class, ITenantImplementationConfiguration, new()
{
    /// <summary>Initializes the provider over a place the store states, read the first time a row is asked for (FDW-9172): resolving the provider reads nothing.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the place's connection.</param>
    /// <param name="place">Reads the place the rows live in; it throws when the store does not state it, and that is not kept.</param>
    /// <param name="containerName">The implementation table.</param>
    public TenantImplementationConfigurationProvider(ILogger<TenantImplementationConfigurationProvider<TConfiguration>> logger, IConfigurationGatewayProvider gatewayProvider, Func<ConfigurationPlace> place, string containerName)
        : base(logger, gatewayProvider, place, containerName)
    {
    }

    /// <summary>Initializes the provider over a stated place.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto <paramref name="dataStoreName"/>.</param>
    /// <param name="dataStoreName">The configuration connection the rows live on.</param>
    /// <param name="pathName">The schema the rows live in.</param>
    /// <param name="containerName">The implementation table.</param>
    public TenantImplementationConfigurationProvider(ILogger<TenantImplementationConfigurationProvider<TConfiguration>> logger, IConfigurationGatewayProvider gatewayProvider, string dataStoreName, string pathName, string containerName)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
    }
}
