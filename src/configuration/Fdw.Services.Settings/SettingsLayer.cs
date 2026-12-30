using System.Collections.Generic;
using Fdw.Services.Abstractions;
using Fdw.Services.Configuration;

namespace Fdw.Services.Settings;

/// <summary>One layer of the settings the inherited settings read: the store it lives in, and its domain and implementation containers.</summary>
/// <param name="DataStore">The store the layer's rows live in.</param>
/// <param name="Domain">The layer's domain container.</param>
/// <param name="Implementation">The layer's implementation container.</param>
/// <param name="Inherited">
/// Whether declaring this layer means the host reads inherited settings: the tenant and organization layers. The server layer alone is read by the
/// server setting provider, which needs nothing else.
/// </param>
public sealed record SettingsLayer(string DataStore, string Domain, string Implementation, bool Inherited)
{
    /// <summary>Gets the layer's two containers.</summary>
    public IReadOnlyList<string> Containers => [Domain, Implementation];

    /// <summary>Reads a layer from its registered providers.</summary>
    /// <param name="domain">The layer's domain provider; its <see cref="IDomainConfigurationProvider.Container"/> is <c>path.table</c>.</param>
    /// <param name="implementation">The layer's implementation provider.</param>
    /// <param name="inherited">Whether declaring the layer means the host reads inherited settings.</param>
    /// <typeparam name="TImplementation">The layer's implementation contract.</typeparam>
    /// <returns>The layer.</returns>
    public static SettingsLayer Of<TImplementation>(
        DomainConfigurationProviderBase<TImplementation> domain, IImplementationConfigurationProvider<TImplementation> implementation, bool inherited)
        where TImplementation : Fdw.Configuration.IImplementationConfiguration
        // Why the table is cut from Container: the domain provider states its container as path.table and its path on its own, and nothing else
        // states the table.
        => new(domain.DataStoreName, domain.Container[(domain.PathName.Length + 1)..], implementation.ContainerName, inherited);
}
