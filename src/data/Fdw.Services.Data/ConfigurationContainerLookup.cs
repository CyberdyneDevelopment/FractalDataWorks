using System;
using System.Collections.Generic;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data;

/// <summary>
/// Walks the ctrl-tier <see cref="IDataStore"/> tree to resolve configuration containers
/// by type name or by section path (category).
/// </summary>
/// <remarks>
/// Replaces the deleted <c>IConfigurationType</c> path as the authoritative source of
/// schema and table metadata for configuration endpoints.
/// </remarks>
public class ConfigurationContainerLookup : IConfigurationContainerLookup
{
    private readonly Func<Result<IReadOnlyList<IDataStore>>> _dataStores;
    private readonly ILogger<ConfigurationContainerLookup> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="ConfigurationContainerLookup"/> class.
    /// </summary>
    /// <param name="dataStores">Gives the declared data stores, or the failure of a gateway that cannot be had.</param>
    /// <param name="logger">Logger for diagnostics.</param>
    public ConfigurationContainerLookup(
        Func<Result<IReadOnlyList<IDataStore>>> dataStores,
        ILogger<ConfigurationContainerLookup>? logger = null)
    {
        _dataStores = dataStores;
        _logger = logger ?? NullLogger<ConfigurationContainerLookup>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Result<IDataContainer> Get(string configTypeName)
    {
        ConfigurationContainerLookupLog<ConfigurationContainerLookup>.LookupStarted(_logger, configTypeName);

        var stores = _dataStores();
        if (!stores.HasSucceeded(out var storesValue) || storesValue is null)
            return stores.PassUp<IDataContainer>();

        foreach (var store in storesValue)
        {
            foreach (var path in store.Paths)
            {
                foreach (var container in path.Containers)
                {
                    if (string.Equals(container.Name, configTypeName, StringComparison.OrdinalIgnoreCase))
                    {
                        ConfigurationContainerLookupLog<ConfigurationContainerLookup>.ContainerResolved(
                            _logger, configTypeName, store.Name, path.Name);
                        return Result<IDataContainer>.Succeeded(container);
                    }
                }
            }
        }

        return Failure.From(ConfigurationContainerLookupLog<ConfigurationContainerLookup>.ContainerNotFound(_logger, configTypeName));
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Result<IReadOnlyList<IDataContainer>> All()
    {
        var stores = _dataStores();
        if (!stores.HasSucceeded(out var storesValue) || storesValue is null)
            return stores.PassUp<IReadOnlyList<IDataContainer>>();

        var result = new List<IDataContainer>();
        foreach (var store in storesValue)
        {
            foreach (var path in store.Paths)
            {
                result.AddRange(path.Containers);
            }
        }
        ConfigurationContainerLookupLog<ConfigurationContainerLookup>.AllResult(_logger, result.Count);
        return Result<IReadOnlyList<IDataContainer>>.Succeeded(result);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Result<IReadOnlyList<IDataContainer>> ByCategory(string sectionPath)
    {
        var stores = _dataStores();
        if (!stores.HasSucceeded(out var storesValue) || storesValue is null)
            return stores.PassUp<IReadOnlyList<IDataContainer>>();

        var result = new List<IDataContainer>();
        foreach (var store in storesValue)
        {
            foreach (var path in store.Paths)
            {
                if (!string.Equals(path.Name, sectionPath, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                result.AddRange(path.Containers);
            }
        }

        ConfigurationContainerLookupLog<ConfigurationContainerLookup>.ByCategoryResult(_logger, sectionPath, result.Count);
        return Result<IReadOnlyList<IDataContainer>>.Succeeded(result);
    }
}
