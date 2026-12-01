using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Connections;
using Fdw.Services.Data.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data;

/// <summary>
/// Decides and makes the writes of a data store that exists (FDW-6968): what the write touches is read from the stored store, each touched path and
/// container is decided at its owner's scope or the store's, each write past an owner that is to be recorded is recorded (FDW-7990), and only then
/// is the store written.
/// </summary>
/// <remarks>
/// <para>
/// Each scope is asked once however many of its items the write touches. An owned item is decided at its owner's scope
/// (<see cref="IDataStoreItemOwnership.MayWrite"/>); a write that touches only owned items is not asked the store's rule,
/// so a member of the owner who holds no store permission can write the container the workspace owns. A change to the store's own fields, or to an
/// item nobody owns, asks the store's rule as before. A write that touches both needs each to pass.
/// </para>
/// <para>
/// Every item whose permit says it is recorded (the platform administrator's override, and a non-member's write while the setting records them) is
/// recorded before the store is written, and nothing is written when the record cannot be kept (<see cref="DataStoreRecordedWriteAudit"/>).
/// </para>
/// <para>
/// Takes the provider through <see cref="IDataStoreUncheckedWrites"/>, internal to this package: the provider's public interface no longer offers the
/// unchecked writes, and this is the one place that makes them.
/// </para>
/// </remarks>
public sealed class DataStoreWrites : IDataStoreWrites
{
    private readonly IDataStoreUncheckedWrites _stores;
    private readonly IDataStoreItemOwnership _ownership;
    private readonly DataStoreRecordedWriteAudit _recorded;
    private readonly ILogger<DataStoreWrites> _logger;

    /// <summary>Initializes a new instance of the <see cref="DataStoreWrites"/> class.</summary>
    /// <param name="stores">Reads the stored store and makes the write: the data store provider, through the writes it does not offer a caller.</param>
    /// <param name="ownership">Reads the owners and decides each scope.</param>
    /// <param name="recorded">Records the writes made past an owner.</param>
    /// <param name="logger">The logger.</param>
    internal DataStoreWrites(
        IDataStoreUncheckedWrites stores, IDataStoreItemOwnership ownership, DataStoreRecordedWriteAudit recorded, ILogger<DataStoreWrites>? logger = null)
    {
        _stores = stores;
        _ownership = ownership;
        _recorded = recorded;
        _logger = logger ?? NullLogger<DataStoreWrites>.Instance;
    }

    /// <inheritdoc />
    public async Task<IGenericResult> UpdateStore(IDataStoreImplementationConfiguration store, CancellationToken cancellationToken = default)
    {
        var stored = await Stored(store.Id, cancellationToken).ConfigureAwait(false);
        if (stored.IsFailure) return stored;

        var changes = DataStoreItemChanges.Between(stored.Value!, store, _logger);
        if (changes.IsFailure) return changes;

        var permitted = await Decide(store, changes.Value!, cancellationToken).ConfigureAwait(false);
        return permitted.IsFailure
            ? permitted
            : await Write(permitted.Value!, () => _stores.Update(store, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IGenericResult> DeleteStore(Guid storeId, CancellationToken cancellationToken = default)
    {
        var stored = await Stored(storeId, cancellationToken).ConfigureAwait(false);
        if (stored.IsFailure) return stored;

        var changes = DataStoreItemChanges.Every(stored.Value!, _logger);
        if (changes.IsFailure) return changes;

        var permitted = await Decide(stored.Value!, changes.Value!, cancellationToken).ConfigureAwait(false);
        return permitted.IsFailure
            ? permitted
            : await Write(permitted.Value!, () => _stores.Delete(storeId, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    // The write, with what it changes past an owner recorded first and the record marked when the write fails. A write that cannot be recorded is not made.
    private async Task<IGenericResult> Write(
        IReadOnlyList<DataStoreRecordedWrite> records, Func<Task<IGenericResult>> write, CancellationToken cancellationToken)
    {
        var recorded = await _recorded.Record(records, cancellationToken).ConfigureAwait(false);
        return recorded.IsFailure
            ? recorded
            : await _recorded.Settle(records, await write().ConfigureAwait(false)).ConfigureAwait(false);
    }

    // The store as it is stored now, whole: its paths, containers, fields, keys and paging.
    private async Task<IGenericResult<IDataStoreImplementationConfiguration>> Stored(Guid storeId, CancellationToken cancellationToken)
    {
        var stored = await _stores.Stored(storeId, cancellationToken).ConfigureAwait(false);
        if (stored.IsFailure) return stored;

        return stored.Value is null
            ? GenericResult<IDataStoreImplementationConfiguration>.Failure(
                DataStoreItemOwnershipLog.StoreNotFoundForWrite(_logger, storeId.ToString("D", CultureInfo.InvariantCulture)))
            : stored;
    }

    // Each scope the write touches, asked once: the owner of each owned item, and the store for its own fields, an item nobody owns, or a write that
    // touches nothing (a save that changes nothing is still a write of the store). Answers the items to record.
    private async Task<IGenericResult<IReadOnlyList<DataStoreRecordedWrite>>> Decide(
        IDataStoreImplementationConfiguration store, DataStoreItemChanges changes, CancellationToken cancellationToken)
    {
        var owners = await _ownership.Owners(store.Id, cancellationToken).ConfigureAwait(false);
        if (owners.IsFailure) return owners.ToNewResult<IReadOnlyList<DataStoreRecordedWrite>>();

        var (owned, storeItem) = Scopes(store.Name, owners.Value!, changes);
        DataStoreItemOwnershipLog.WriteDecided(_logger, store.Name, changes.Items.Count, owned.Count + (storeItem is null ? 0 : 1));

        var records = await DecideOwners(store.Id, owned, cancellationToken).ConfigureAwait(false);
        if (records.IsFailure || storeItem is null) return records;

        var permitted = await _ownership.MayWrite(store.Id, storeItem, null, cancellationToken).ConfigureAwait(false);
        return permitted.IsFailure ? permitted.ToNewResult<IReadOnlyList<DataStoreRecordedWrite>>() : records;
    }

    // What the write touches, by the scope that decides it: the owned items of each owner, and the first thing the store's rule decides, if any.
    private static (IReadOnlyCollection<List<OwnedChange>> Owned, DataStoreItemAddress? StoreItem) Scopes(
        string storeName, DataStoreItemOwners owners, DataStoreItemChanges changes)
    {
        var byOwner = new Dictionary<Guid, List<OwnedChange>>();
        DataStoreItemAddress? storeItem = changes.StoreChanged || changes.Items.Count == 0
            ? new DataStoreItemAddress(storeName, string.Empty, null)
            : null;

        foreach (var change in changes.Items)
        {
            var address = new DataStoreItemAddress(storeName, change.Path.Name, change.Container?.Name);
            if (owners.Of(change.Path, change.Container) is { } owner)
            {
                byOwner.TryAdd(owner.WorkspaceId, []);
                byOwner[owner.WorkspaceId].Add(new OwnedChange(address, owner, change));
            }
            else
            {
                storeItem ??= address;
            }
        }

        return (byOwner.Values, storeItem);
    }

    // Each owner asked once; when the permit says the write is recorded, every item of that owner the write touches is one to record.
    private async Task<IGenericResult<IReadOnlyList<DataStoreRecordedWrite>>> DecideOwners(
        Guid storeId, IReadOnlyCollection<List<OwnedChange>> owned, CancellationToken cancellationToken)
    {
        var records = new List<DataStoreRecordedWrite>();
        foreach (var items in owned)
        {
            var permitted = await _ownership.MayWrite(storeId, items[0].Item, items[0].Owner, cancellationToken).ConfigureAwait(false);
            if (permitted.IsFailure) return permitted.ToNewResult<IReadOnlyList<DataStoreRecordedWrite>>();

            if (permitted.Value!.Recorded is { } bypass)
            {
                var userId = permitted.Value.UserId;
                records.AddRange(items.Select(item => DataStoreRecordedWrite.OfChange(
                    userId, bypass with { Owner = item.Owner }, storeId, item.Item, item.Change)));
            }
        }

        return GenericResult<IReadOnlyList<DataStoreRecordedWrite>>.Success(records);
    }

    // One owned path or container a write touches, with the owner whose scope decides it.
    private sealed record OwnedChange(DataStoreItemAddress Item, DataStoreItemOwner Owner, DataStoreItemChange Change);
}
