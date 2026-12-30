using System;
using System.Collections.Generic;
using Fdw.Data.Abstractions;
using Fdw.Data.Abstractions.Results;
using Fdw.Results;
using Fdw.Services.Data.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.DataNodes;

/// <summary>
/// Runtime implementation of <see cref="IDataStore"/>.
/// Eagerly constructed with a path list; <see cref="Path"/> does O(1) dictionary lookup by name.
/// </summary>
internal sealed class DataStore : IDataStore, ISiblingDataStores
{
    private Dictionary<string, IDataNodePath> _pathIndex;
    private bool _pathsFinalized;

    private readonly ILogger<Builders.DataStoreBuilderBase> _logger;

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public Guid? ConnectionId { get; }

    /// <inheritdoc />
    public IReadOnlyList<IDataNodePath> Paths { get; private set; }

    /// <inheritdoc />
    public IReadOnlyList<IDataStore> Siblings { get; private set; } = [];

    /// <inheritdoc />
    public string? Description { get; }

    /// <inheritdoc />
    public IReadOnlyList<IDataNode> Nodes => Paths;

    /// <inheritdoc />
    [ReturnsResultCodes(31004, 31572)]
    public Result<IDataNode> Node(string name)
    {
        if (_pathIndex.TryGetValue(name, out var path))
            return Result<IDataNode>.Succeeded(path);

        return PathNotFoundResult<IDataNode>(name);
    }

    /// <inheritdoc />
    public bool DeclaredByHost { get; }

    internal DataStore(string name, Guid? connectionId, IReadOnlyList<IDataNodePath> paths, bool declaredByHost, string? description = null, ILogger<Builders.DataStoreBuilderBase>? logger = null)
    {
        DeclaredByHost = declaredByHost;
        Name = name;
        ConnectionId = connectionId;
        Paths = paths;
        Description = description;
        _logger = logger ?? NullLogger<Builders.DataStoreBuilderBase>.Instance;

        _pathIndex = BuildIndex(paths);
    }

    internal void SetPaths(IReadOnlyList<IDataNodePath> paths)
    {
        if (_pathsFinalized)
            throw new InvalidOperationException($"DataStore '{Name}' paths already finalized.");

        _pathsFinalized = true;
        Paths = paths;
        _pathIndex = BuildIndex(paths);
    }

    // The other stores of this store's connection, set once by the builder that read them (FDW-9967).
    internal void SetSiblings(IReadOnlyList<IDataStore> siblings) => Siblings = siblings;

    private static Dictionary<string, IDataNodePath> BuildIndex(IReadOnlyList<IDataNodePath> paths)
    {
        var index = new Dictionary<string, IDataNodePath>(StringComparer.Ordinal);
        foreach (var p in paths)
        {
            index.TryAdd(p.Name, p);
        }

        return index;
    }

    /// <inheritdoc />
    [ReturnsResultCodes(31004, 31572)]
    public Result<IDataNodePath> Path(string name)
    {
        if (_pathIndex.TryGetValue(name, out var path))
            return Result<IDataNodePath>.Succeeded(path);

        return PathNotFoundResult<IDataNodePath>(name);
    }

    [ReturnsResultCodes(31004, 31572)]
    private Result<T> PathNotFoundResult<T>(string name) =>
        Failure.From(DataStoreLoaderLog<Builders.DataStoreBuilderBase>.PathNotFound(_logger, name, Name)).Chain(DataStoresResultCodes.DataPathNotFound, ResultDetails.Create("PathName", name, "DataStoreName", Name));
}
