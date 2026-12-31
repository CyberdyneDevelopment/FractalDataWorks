using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Connections;
using Fdw.Services.Data.Logging;
using Fdw.Services.Data.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Endpoints;

/// <summary>
/// The one place an answer about a path or a container is given its owner and what the caller may do about it (FDW-6967, FDW-8015).
/// </summary>
/// <remarks>
/// Every endpoint that answers paths or containers gives all of them to <see cref="Show"/> at once, so the ownership service reads in sets and
/// decides; nothing is decided here.
/// </remarks>
internal static class DataStoreItemOwnerReads
{
    /// <summary>Reads the record of the store with this name, for the Id its items' owners and rights are asked by.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="stores">Reads the store's record.</param>
    /// <param name="storeName">The store's name.</param>
    /// <param name="logger">The logger a store that is not there is reported to.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>The store's record; a failure with the result code <c>CallerRightsNotDecided</c> when it cannot be read (a canceled read stays
    /// canceled), and the store's not-found failure when it is not there.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result<IDataStoreImplementationConfiguration>> Store<TOwner>(
        IDataStoreConfigurationProvider stores, string storeName, ILogger<TOwner> logger, CancellationToken ct)
    {
        var store = await stores.Get(storeName, ConfigurationLevels.RecordOnly, ct).ConfigureAwait(false);
        if (!store.HasSucceeded(out var storeValue))
        {
            return ct.IsCancellationRequested
                ? store
                : store.Chain(DataServiceResultCodes.ByName("CallerRightsNotDecided"), logger, ResultDetails.Create("items", string.Concat("'", storeName, "'"), "read", "the data store's record"));
        }

        return storeValue is null
            ? Failure.From(DataStoreItemOwnershipLog<TOwner>.StoreNotFound(logger, storeName))
            : store;
    }

    /// <summary>Gives every answer its owner and what the caller may do about it.</summary>
    /// <param name="ownership">Reads the owners and decides.</param>
    /// <param name="answers">Each answer with the path or container it is about.</param>
    /// <param name="ct">The cancellation token.</param>
    /// <returns>Success once every answer is filled; the failure when the owners or the caller's rights cannot be decided, and nothing is filled.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    internal static async Task<Result> Show(
        IDataStoreItemOwnership ownership, IReadOnlyList<(DataStoreItemReference Item, IDataStoreItemOwnerAnswer Answer)> answers, CancellationToken ct)
    {
        var standings = await ownership.Standings([.. answers.Select(answer => answer.Item)], ct).ConfigureAwait(false);
        if (!standings.HasSucceeded(out var standingsValue)) return standings.PassUp();

        for (var index = 0; index < answers.Count; index++)
        {
            var standing = standingsValue![index];
            var answer = answers[index].Answer;
            answer.Owner = DataStoreItemOwnerResponse.From(standing.Owner);
            answer.MaySetOwner = standing.MaySetOwner;
            answer.MayReleaseOwner = standing.MayReleaseOwner;
            answer.OwnerChangeByOverride = standing.OwnerChangeByOverride;
            answer.OwnerChangeRecorded = standing.OwnerChangeRecorded;
        }

        return Result.Succeeded();
    }

    /// <summary>The mapped paths of one store, and the containers each answers, as the items to show.</summary>
    /// <param name="storeId">The store's Id.</param>
    /// <param name="storeName">The store's name.</param>
    /// <param name="paths">The mapped paths.</param>
    /// <returns>Each answer with its item.</returns>
    internal static List<(DataStoreItemReference Item, IDataStoreItemOwnerAnswer Answer)> Paths(
        Guid storeId, string storeName, IEnumerable<DataStorePathResponse> paths) =>
        [.. paths.SelectMany(path => path.Containers
            .Select(container => Container(storeId, storeName, path.Id, path.Name, container.Id, container.Name, container))
            .Prepend((new DataStoreItemReference(storeId, path.Id, null, new DataStoreItemAddress(storeName, path.Name, null)), path)))];

    /// <summary>One container's answer as an item to show.</summary>
    /// <param name="storeId">The store's Id.</param>
    /// <param name="storeName">The store's name.</param>
    /// <param name="pathId">The path's Id.</param>
    /// <param name="pathName">The path's name.</param>
    /// <param name="containerId">The container's Id.</param>
    /// <param name="containerName">The container's name.</param>
    /// <param name="answer">The answer about it.</param>
    /// <returns>The answer with its item.</returns>
    internal static (DataStoreItemReference Item, IDataStoreItemOwnerAnswer Answer) Container(
        Guid storeId, string storeName, Guid pathId, string pathName, Guid containerId, string containerName, IDataStoreItemOwnerAnswer answer) =>
        (new DataStoreItemReference(storeId, pathId, containerId, new DataStoreItemAddress(storeName, pathName, containerName)), answer);
}
