using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Services.Connections;
using Fdw.Results;

namespace Fdw.Services.Data.Promotions;

/// <summary>Finds a path or a container of a shared data store by its Id, or by the names it is addressed by (FDW-8983).</summary>
/// <remarks>
/// Owner rows and promotions name an item by its Id and nothing else, and a path or container belongs to exactly one store, so the stores are read whole, as the caller,
/// and searched. The read is made once for a locator, which the host scopes to one request, and its answer stands for every later find in that scope: a failed read, or a first call that was cancelled, answers them all
/// the same way until the request ends; the next request has its own scope and reads again. A store the caller cannot read is not searched: the item is then not found, and the promotion answers that as it does for any item it cannot read.
/// </remarks>
internal sealed class DataStoreItemLocator
{
    private readonly Func<CancellationToken, Task<IGenericResult<IReadOnlyList<IDataStoreImplementationConfiguration>>>> _stores;
    private Task<IGenericResult<IReadOnlyList<IDataStoreImplementationConfiguration>>>? _read;

    /// <summary>Initializes a new instance of the <see cref="DataStoreItemLocator"/> class.</summary>
    /// <param name="stores">Reads every data store whole, as the caller; the host states it from the data store provider.</param>
    internal DataStoreItemLocator(Func<CancellationToken, Task<IGenericResult<IReadOnlyList<IDataStoreImplementationConfiguration>>>> stores) => _stores = stores;

    /// <summary>Reads the stores once for this locator, which the host scopes to one request: a promotion of many items reads every store whole once, not once for each item.</summary>
    /// <param name="cancellationToken">A token to cancel the operation; the first read's is the one that counts.</param>
    /// <returns>What the first read answered.</returns>
    private Task<IGenericResult<IReadOnlyList<IDataStoreImplementationConfiguration>>> Stores(CancellationToken cancellationToken) =>
        _read ??= _stores(cancellationToken);

    /// <summary>Finds a path by its Id.</summary>
    /// <param name="pathId">The path's Id.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Where the path is; a successful null when no store holds it; a failed read, passed up as it is.</returns>
    internal async Task<IGenericResult<DataStoreItemLocation?>> FindPath(Guid pathId, CancellationToken cancellationToken = default)
    {
        var stores = await Stores(cancellationToken).ConfigureAwait(false);
        if (stores.IsFailure || stores.Value is not { } read)
            return stores.ToNewResult<DataStoreItemLocation?>();

        foreach (var store in read)
        {
            if (store.Paths.FirstOrDefault(path => path.Id == pathId) is { } found)
                return GenericResult<DataStoreItemLocation?>.Success(new DataStoreItemLocation(store, found, null));
        }

        return GenericResult<DataStoreItemLocation?>.Success(null);
    }

    /// <summary>Finds a container by its Id.</summary>
    /// <param name="containerId">The container's Id.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Where the container is; a successful null when no store holds it; a failed read, passed up as it is.</returns>
    internal async Task<IGenericResult<DataStoreItemLocation?>> FindContainer(Guid containerId, CancellationToken cancellationToken = default)
    {
        var stores = await Stores(cancellationToken).ConfigureAwait(false);
        if (stores.IsFailure || stores.Value is not { } read)
            return stores.ToNewResult<DataStoreItemLocation?>();

        foreach (var store in read)
        {
            foreach (var path in store.Paths)
            {
                if (path.Containers.FirstOrDefault(container => container.Id == containerId) is { } found)
                    return GenericResult<DataStoreItemLocation?>.Success(new DataStoreItemLocation(store, path, found));
            }
        }

        return GenericResult<DataStoreItemLocation?>.Success(null);
    }
}
