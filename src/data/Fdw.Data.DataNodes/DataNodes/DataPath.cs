using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Services.Connections;
using Fdw.Data.Abstractions;
using Fdw.Data.Abstractions.Results;
using Fdw.Results;
using Fdw.Services.Data.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.DataNodes;

/// <summary>
/// Runtime implementation of <see cref="IDataNodePath"/>.
/// Eagerly constructed with a container list; <see cref="Container"/> does O(1) dictionary lookup by name.
/// </summary>
internal sealed class DataPath : IGuardedDataPath
{
    private System.Collections.Generic.Dictionary<string, IDataContainer> _containerIndex;
    private bool _containersFinalized;
    private readonly Dictionary<string, string> _requiredPermissions;

    private readonly ILogger<Builders.DataStoreBuilderBase> _logger;

    /// <inheritdoc />
    public string Name { get; }

    /// <summary>The physical value of the path.</summary>
    public string PathValue { get; } = string.Empty;

    /// <inheritdoc />
    public IDataStore Store { get; }

    /// <inheritdoc />
    public IReadOnlyList<IDataContainer> Containers { get; private set; }

    /// <inheritdoc />
    public string? Description { get; }

    /// <inheritdoc />
    public IReadOnlyList<IDataNode> Nodes => Containers;

    /// <inheritdoc />
    [ReturnsResultCodes(31002, 31573)]
    public Result<IDataNode> Node(string name)
    {
        if (_containerIndex.TryGetValue(name, out var container))
            return Result<IDataNode>.Succeeded(container);

        return ContainerNotFoundResult<IDataNode>(name);
    }

    /// <inheritdoc />
    public IReadOnlyList<DataPathPolicy> Policies { get; }

    /// <inheritdoc />
    public string? RequiredPermission(string containerName) => _requiredPermissions.GetValueOrDefault(containerName);

    // The path as its configuration states it, with no containers yet: the builder sets them. What it states of who may read is kept here, for every container
    // of the path and not only those a slice builds.
    internal DataPath(DataPathConfiguration configuration, IDataStore store, ILogger<Builders.DataStoreBuilderBase>? logger = null)
        : this(configuration.Name, store, [], configuration.Description, logger)
    {
        PathValue = configuration.PathValue;
        Policies = [.. configuration.Policies.Where(policy => !policy.IsDeleted).Select(policy => new DataPathPolicy(policy.PolicyName, policy.TenantId))];
        foreach (var container in configuration.Containers)
        {
            if (container.RequiredPermission is { } permission && !string.IsNullOrWhiteSpace(permission))
                _requiredPermissions[container.Name] = permission;
        }
    }

    internal DataPath(string name, IDataStore store, IReadOnlyList<IDataContainer> containers, string? description = null, ILogger<Builders.DataStoreBuilderBase>? logger = null)
    {
        Policies = [];
        _requiredPermissions = new Dictionary<string, string>(StringComparer.Ordinal);
        Name = name;
        Store = store;
        Containers = containers;
        Description = description;
        _logger = logger ?? NullLogger<Builders.DataStoreBuilderBase>.Instance;

        _containerIndex = BuildIndex(containers);
    }

    internal void SetContainers(IReadOnlyList<IDataContainer> containers)
    {
        if (_containersFinalized)
            throw new System.InvalidOperationException($"DataPath '{Name}' containers already finalized.");

        _containersFinalized = true;
        Containers = containers;
        _containerIndex = BuildIndex(containers);
    }

    private static Dictionary<string, IDataContainer> BuildIndex(IReadOnlyList<IDataContainer> containers)
    {
        var index = new Dictionary<string, IDataContainer>(StringComparer.Ordinal);
        foreach (var c in containers)
        {
            index.TryAdd(c.Name, c);
        }

        return index;
    }

    /// <inheritdoc />
    [ReturnsResultCodes(31002, 31573)]
    public Result<IDataContainer> Container(string name)
    {
        if (_containerIndex.TryGetValue(name, out var container))
            return Result<IDataContainer>.Succeeded(container);

        return ContainerNotFoundResult<IDataContainer>(name);
    }

    [ReturnsResultCodes(31002, 31573)]
    private Result<T> ContainerNotFoundResult<T>(string name) =>
        Failure.From(DataStoreLoaderLog<Builders.DataStoreBuilderBase>.ContainerNotFoundInPath(_logger, name, Name)).Chain(DataStoresResultCodes.ContainerNotFoundInPath, ResultDetails.Create("ContainerName", name, "PathName", Name, "DataStoreName", Store.Name));
}
