using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections;
using Fdw.Services.Data.Logging;
using Fdw.Services.Workspaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data;

/// <summary>
/// Decides, for a workspace that owns paths or containers, a release of them, when a detach, a close or a delete of the workspace would make one,
/// and a change that gives someone standing in it (FDW-8121).
/// </summary>
/// <remarks>
/// It decides nothing of its own. A release asks <see cref="IDataStoreItemOwnership.MayWrite"/>, the decision of a write of the item, once for each
/// data store among them; standing asks <see cref="IDataStoreItemOwnership.MayGiveStanding"/>. Everything is decided before anything changes, so
/// one refusal leaves everything as it was. What the permits say is recorded is recorded before the change and marked when the change fails. A row
/// whose path or container no data store of the tenant holds owns nothing, and is released with the rest.
/// </remarks>
internal sealed class DataStoreOwnedItemGate : IWorkspaceOwnedItemGate
{
    // A store, its paths and their containers.
    private const int ThroughContainers = 2;

    private readonly IDataStoreConfigurationProvider _stores;
    private readonly IDataStoreItemOwnership _ownership;
    private readonly DataStoreRecordedWriteAudit _recorded;
    private readonly IAuthenticationContextAccessor _accessor;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="DataStoreOwnedItemGate"/> class.</summary>
    /// <param name="stores">Finds the data store of each item.</param>
    /// <param name="ownership">The one decision.</param>
    /// <param name="recorded">Records the releases made past an owner.</param>
    /// <param name="accessor">The caller's authentication context.</param>
    /// <param name="logger">The logger.</param>
    internal DataStoreOwnedItemGate(
        IDataStoreConfigurationProvider stores, IDataStoreItemOwnership ownership, DataStoreRecordedWriteAudit recorded,
        IAuthenticationContextAccessor accessor, ILogger? logger)
    {
        _stores = stores;
        _ownership = ownership;
        _recorded = recorded;
        _accessor = accessor;
        _logger = logger ?? NullLogger.Instance;
    }

    /// <inheritdoc />
    public async Task<IGenericResult> Release(
        IWorkspaceImplementationConfiguration workspace, IReadOnlyList<WorkspaceResourceConfiguration> released,
        Func<CancellationToken, Task<IGenericResult>> change, CancellationToken cancellationToken = default)
    {
        var owned = WorkspaceOwnedItems.Decided(workspace.Name, released, _logger);
        if (!owned.IsSuccess || owned.Value is null) return owned;
        if (owned.Value.Count == 0) return await change(cancellationToken).ConfigureAwait(false);

        var records = await Decide(workspace, owned.Value, cancellationToken).ConfigureAwait(false);
        return !records.IsSuccess || records.Value is null
            ? records
            : await Recorded(records.Value, change, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<IGenericResult> Admit(
        IWorkspaceImplementationConfiguration workspace, WorkspaceStandingGrant grant,
        Func<CancellationToken, Task<IGenericResult>> change, CancellationToken cancellationToken = default)
    {
        var owned = WorkspaceOwnedItems.Decided(workspace.Name, workspace.Resources, _logger);
        if (!owned.IsSuccess || owned.Value is null) return owned;
        if (owned.Value.Count == 0) return await change(cancellationToken).ConfigureAwait(false);

        var permitted = await _ownership.MayGiveStanding(workspace, cancellationToken).ConfigureAwait(false);
        if (!permitted.IsSuccess || permitted.Value is null) return permitted;

        IReadOnlyList<DataStoreRecordedWrite> records = permitted.Value.RecordedAs is { } type
            ? [DataStoreRecordedWrite.OfStanding(permitted.Value.UserId, type, workspace, grant)]
            : [];
        return await Recorded(records, change, cancellationToken).ConfigureAwait(false);
    }

    // The change, with what it records kept first and marked when the change fails. A change that cannot be recorded is not made.
    private async Task<IGenericResult> Recorded(
        IReadOnlyList<DataStoreRecordedWrite> records, Func<CancellationToken, Task<IGenericResult>> change, CancellationToken cancellationToken)
    {
        var recorded = await _recorded.Record(records, cancellationToken).ConfigureAwait(false);
        return recorded.IsFailure
            ? recorded
            : await _recorded.Settle(records, await change(cancellationToken).ConfigureAwait(false)).ConfigureAwait(false);
    }

    // Every item decided, store by store; answers what is to be recorded, or the first refusal.
    private async Task<IGenericResult<IReadOnlyList<DataStoreRecordedWrite>>> Decide(
        IWorkspaceImplementationConfiguration workspace, IReadOnlyList<WorkspaceResourceConfiguration> rows, CancellationToken cancellationToken)
    {
        var found = await Locate(workspace, rows, cancellationToken).ConfigureAwait(false);
        if (!found.IsSuccess || found.Value is null) return found.ToNewResult<IReadOnlyList<DataStoreRecordedWrite>>();

        var records = new List<DataStoreRecordedWrite>();
        foreach (var store in found.Value.GroupBy(item => item.Store.Id))
        {
            var decided = await DecideStore(workspace, store.Key, [.. store], cancellationToken).ConfigureAwait(false);
            if (!decided.IsSuccess || decided.Value is null) return decided;

            records.AddRange(decided.Value);
        }

        return GenericResult<IReadOnlyList<DataStoreRecordedWrite>>.Success(records);
    }

    // The items of one store: one owner, so asked once, and what the permit says is recorded is recorded for each of them.
    private async Task<IGenericResult<IReadOnlyList<DataStoreRecordedWrite>>> DecideStore(
        IWorkspaceImplementationConfiguration workspace, Guid storeId, IReadOnlyList<DataStoreOwnedItem> items, CancellationToken cancellationToken)
    {
        var owners = await _ownership.Owners(storeId, cancellationToken).ConfigureAwait(false);
        if (!owners.IsSuccess || owners.Value is null) return owners.ToNewResult<IReadOnlyList<DataStoreRecordedWrite>>();

        var owned = new List<(DataStoreOwnedItem Item, DataStoreItemOwner Owner)>(items.Count);
        foreach (var item in items)
        {
            if (owners.Value.OwnOf(item.Target.Path, item.Target.Container) is not { } owner || owner.WorkspaceId != workspace.Id)
            {
                return GenericResult<IReadOnlyList<DataStoreRecordedWrite>>.Failure(
                    DataStoreItemOwnershipLog.OwnerRowNotRead(_logger, item.Address.ToString(), workspace.Name));
            }

            owned.Add((item, owner));
        }

        var permitted = await _ownership.MayWrite(storeId, owned[0].Item.Address, owned[0].Owner, cancellationToken).ConfigureAwait(false);
        if (!permitted.IsSuccess || permitted.Value is null) return permitted.ToNewResult<IReadOnlyList<DataStoreRecordedWrite>>();

        IReadOnlyList<DataStoreRecordedWrite> records = permitted.Value.Recorded is { } bypass
            ? [.. owned.Select(entry => DataStoreRecordedWrite.OfRelease(
                permitted.Value.UserId, bypass with { Owner = entry.Owner }, storeId, entry.Item.Address, entry.Item.Target))]
            : [];
        return GenericResult<IReadOnlyList<DataStoreRecordedWrite>>.Success(records);
    }

    // Each row's path or container, looked for in the data stores of the workspace's tenant, read as that tenant.
    private async Task<IGenericResult<IReadOnlyList<DataStoreOwnedItem>>> Locate(
        IWorkspaceImplementationConfiguration workspace, IReadOnlyList<WorkspaceResourceConfiguration> rows, CancellationToken cancellationToken)
    {
        if (workspace.TenantId is not { } tenantId)
        {
            return GenericResult<IReadOnlyList<DataStoreOwnedItem>>.Failure(
                DataStoreItemOwnershipLog.ReleasingWorkspaceWithoutTenant(_logger, workspace.Name));
        }

        IGenericResult<IReadOnlyList<IDataStoreImplementationConfiguration>> stores;
        using (new SystemAuthenticationContextScope(_accessor, tenantId))
        {
            stores = await _stores.Get(ThroughContainers, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
        }

        if (!stores.IsSuccess || stores.Value is null) return stores.ToNewResult<IReadOnlyList<DataStoreOwnedItem>>();

        var found = new List<DataStoreOwnedItem>(rows.Count);
        foreach (var row in rows)
        {
            if (Find(stores.Value, row) is { } item)
                found.Add(item);
            else
                DataStoreItemOwnershipLog.StaleOwnerRowReleased(
                    _logger, workspace.Name, row.ResourceType, row.ResourceId.ToString("D", CultureInfo.InvariantCulture));
        }

        return GenericResult<IReadOnlyList<DataStoreOwnedItem>>.Success(found);
    }

    // The item a row owns: a path by its Id, or a container by its Id under any path; null when no store holds it.
    private static DataStoreOwnedItem? Find(IReadOnlyList<IDataStoreImplementationConfiguration> stores, WorkspaceResourceConfiguration row)
    {
        var paths = stores.SelectMany(store => store.Paths.Select(path => (Store: store, Path: path)));
        return string.Equals(row.ResourceType, DataPathResourceKind.KindName, StringComparison.Ordinal)
            ? paths.Where(entry => entry.Path.Id == row.ResourceId)
                .Select(entry => new DataStoreOwnedItem(entry.Store, new DataStoreItemTarget(entry.Path, null), row))
                .FirstOrDefault()
            : paths.SelectMany(entry => entry.Path.Containers.Where(container => container.Id == row.ResourceId)
                    .Select(container => new DataStoreOwnedItem(entry.Store, new DataStoreItemTarget(entry.Path, container), row)))
                .FirstOrDefault();
    }
}
