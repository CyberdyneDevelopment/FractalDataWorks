using System;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Multitenancy.Abstractions;
using Microsoft.Extensions.Logging;
using Fdw.Services.Organizations.Configuration;

namespace Fdw.Services.Organizations;

/// <summary>Supplies the organization implementation's own configuration, read from <c>tenant.OrganizationConfiguration</c>.</summary>
public sealed class OrganizationImplementationConfigurationProvider
    : ImplementationProviderBase<OrganizationImplementationConfiguration, IOrganizationImplementationConfiguration>,
      IOrganizationImplementationConfigurationProvider
{
    /// <summary>Initializes the provider.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto <paramref name="dataStoreName"/>.</param>
    /// <param name="dataStoreName">The configuration connection the rows live on.</param>
    /// <param name="pathName">The schema the rows live in.</param>
    /// <param name="containerName">The implementation table.</param>
    public OrganizationImplementationConfigurationProvider(
        ILogger<OrganizationImplementationConfigurationProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
    }

    /// <summary>Initializes the provider over a place the store states, read the first time a row is asked for (FDW-9172, h925): resolving the provider reads nothing.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the place's connection.</param>
    /// <param name="place">Reads the place the rows live in; it throws when the store does not state it, and that is not kept.</param>
    /// <param name="containerName">The implementation table.</param>
    public OrganizationImplementationConfigurationProvider(
        ILogger<OrganizationImplementationConfigurationProvider> logger,
        IConfigurationGatewayProvider gatewayProvider,
        Func<ConfigurationPlace> place,
        string containerName)
        : base(logger, gatewayProvider, place, containerName)
    {
    }
}
