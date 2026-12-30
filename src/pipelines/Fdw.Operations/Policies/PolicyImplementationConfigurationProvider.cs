using Fdw.Operations.Abstractions.Policies;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Policies;

/// <summary>The table of one policy type (FDW-9493), as the type's option registers it under its name with the policy domain.</summary>
/// <typeparam name="TConfiguration">The configuration of the policy type.</typeparam>
public sealed class PolicyImplementationConfigurationProvider<TConfiguration>
    : ImplementationProviderBase<TConfiguration, IPolicyImplementationConfiguration>
    where TConfiguration : class, IPolicyImplementationConfiguration, new()
{
    /// <summary>Initializes a new instance of the <see cref="PolicyImplementationConfigurationProvider{TConfiguration}"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="gatewayProvider">The configuration gateways.</param>
    /// <param name="dataStoreName">The data store the type's table is in.</param>
    /// <param name="pathName">The path (schema) of the type's table.</param>
    /// <param name="containerName">The type's table.</param>
    public PolicyImplementationConfigurationProvider(
        ILogger<PolicyImplementationConfigurationProvider<TConfiguration>> logger,
        IConfigurationGatewayProvider gatewayProvider,
        string dataStoreName,
        string pathName,
        string containerName)
        : base(logger, gatewayProvider, dataStoreName, pathName, containerName)
    {
    }
}
