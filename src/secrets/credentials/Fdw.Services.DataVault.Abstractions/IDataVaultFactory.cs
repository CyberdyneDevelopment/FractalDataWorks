using Fdw.Abstractions;
using Fdw.Configuration;

namespace Fdw.Services.DataVault.Abstractions;

/// <summary>
/// Marker interface for data vault factories.
/// </summary>
public interface IDataVaultFactory
{
}

/// <summary>
/// Generic interface for data vault factories with typed configuration.
/// </summary>
/// <typeparam name="TVault">The data vault service type to create.</typeparam>
/// <typeparam name="TConfiguration">The configuration type for the vault.</typeparam>
/// <remarks>
/// A factory builds synchronously, as every service factory does. A vault's configuration carries pointers (a connection name, a
/// secret-manager name, a pepper secret name); resolving them is asynchronous I/O, and the vault's implementation provider does it and
/// hands the connection and pepper to its factory, as a connection's provider hands its factory a resolved secret (FDW-8471, FDW-8472).
/// </remarks>
public interface IDataVaultFactory<TVault, TConfiguration> : IDataVaultFactory, IServiceFactory<TVault, TConfiguration>
    where TVault : IDataVault
    where TConfiguration : IGenericConfiguration
{
}
