using Fdw.Results;
using System.Threading.Tasks;
using System.Threading;
using System;
using System.Collections.Generic;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Fdw.Services.Tenants.Configuration;

namespace Fdw.Services.Tenants;

/// <summary>Supplies the configured tenants, read from <c>tenant.Tenants</c> through the configuration gateway (FDW-9986).</summary>
[NotLimitedToTenant("The tenant column of a tenant does not hold that tenant.")]
public sealed class TenantConfigurationProvider
    : DomainConfigurationProviderBase<ITenantImplementationConfiguration, TenantDomainConfiguration>,
      ITenantConfigurationProvider
{
    /// <summary>Initializes the provider over a place the store states, read the first time a row is asked for (FDW-9172): resolving the provider reads nothing.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto the place's connection.</param>
    /// <param name="place">Reads the place the rows live in; it throws when the store does not state it, and that is not kept.</param>
    /// <param name="containerName">The domain table.</param>
    public TenantConfigurationProvider(ILogger<TenantConfigurationProvider> logger, IConfigurationGatewayProvider gatewayProvider, Func<ConfigurationPlace> place, string containerName)
        : base(logger, gatewayProvider, place, containerName)
    {
    }

    /// <summary>Initializes the provider over a stated place.</summary>
    /// <param name="logger">Logger for this provider instance.</param>
    /// <param name="gatewayProvider">Supplies the gateway onto <paramref name="dataStoreName"/>.</param>
    /// <param name="dataStoreName">The configuration connection the rows live on.</param>
    /// <param name="pathName">The schema the rows live in.</param>
    /// <param name="containerName">The domain table.</param>
    public TenantConfigurationProvider(ILogger<TenantConfigurationProvider> logger, IConfigurationGatewayProvider gatewayProvider, string dataStoreName, string pathName, string containerName)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<ITenantImplementationConfiguration>> Change(
        Guid id, Func<ITenantImplementationConfiguration, Result> change, CancellationToken cancellationToken = default)
        => ChangeStored(id, change, cancellationToken);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyList<ITenantImplementationConfiguration>>> GetDeleted(CancellationToken cancellationToken = default)
        => GetStoredDeleted(cancellationToken);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<ITenantImplementationConfiguration>> Restore(Guid id, CancellationToken cancellationToken = default)
        => RestoreStored(id, cancellationToken);
}
