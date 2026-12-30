using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Connections;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data;

/// <summary>
/// Judges a run's writes of owned paths and containers when the run is admitted (FDW-8482): finds each written item and its owner, asks the one
/// ownership decision for each owner as the identity the run acts with, and records what the permits ask for, all or nothing.
/// </summary>
/// <remarks>
/// <para>
/// The stored store is read as the run's identity, narrowed to the containers the run writes. A path the run states and the store records covers a
/// table the path does not record, so a run that creates a table in an owned path is judged at the path's owner. A container stated without a path
/// is every recorded container of that name, and each is judged. A path or container the store does not record can have no owner.
/// </para>
/// <para>
/// The ownership decision and the workspace's own rule read the caller from the ambient context, so the run's identity is the ambient one while the
/// items are judged and recorded, and the previous one is restored afterwards.
/// </para>
/// </remarks>
public sealed class DataStoreRunWrites : IDataStoreRunWrites
{
    private readonly IDataStoreConfigurationProvider _stores;
    private readonly IDataStoreItemOwnership _ownership;
    private readonly DataStoreRecordedWriteAudit _recorded;
    private readonly IAuthenticationContextAccessor _accessor;
    private readonly ILogger<DataStoreRunWrites> _logger;

    /// <summary>Initializes a new instance of the <see cref="DataStoreRunWrites"/> class.</summary>
    /// <param name="stores">Reads the stored data stores.</param>
    /// <param name="ownership">Reads the owners and decides each scope.</param>
    /// <param name="recorded">Records the runs admitted past an owner.</param>
    /// <param name="accessor">The ambient caller, which is the run's identity while its writes are judged.</param>
    /// <param name="logger">The logger.</param>
    internal DataStoreRunWrites(
        IDataStoreConfigurationProvider stores, IDataStoreItemOwnership ownership, DataStoreRecordedWriteAudit recorded,
        IAuthenticationContextAccessor accessor, ILogger<DataStoreRunWrites>? logger = null)
    {
        _stores = stores;
        _ownership = ownership;
        _recorded = recorded;
        _accessor = accessor;
        _logger = logger ?? NullLogger<DataStoreRunWrites>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Admit(
        IAuthenticationContext runner, string pipelineName, IReadOnlyList<DataStoreRunTarget> targets, CancellationToken cancellationToken = default)
    {
        if (targets.Count == 0) return Result.Succeeded();

        var previous = _accessor.Current;
        _accessor.Current = runner;
        try
        {
            var records = await Decide(runner, pipelineName, targets, cancellationToken).ConfigureAwait(false);
            return !records.HasSucceeded(out var recordsValue) || recordsValue is null
                ? records.PassUp()
                : await _recorded.Record(recordsValue, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _accessor.Current = previous;
        }
    }

    // Every owned item the run writes, then one decision for each store and owner among them; answers what is to be recorded, or the first refusal.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<DataStoreRecordedWrite>>> Decide(
        IAuthenticationContext runner, string pipelineName, IReadOnlyList<DataStoreRunTarget> targets, CancellationToken cancellationToken)
    {
        var owned = new List<DataStoreRunItem>();
        foreach (var store in targets.GroupBy(target => target.StoreName, StringComparer.OrdinalIgnoreCase))
        {
            var found = await Owned(store.Key, [.. store], cancellationToken).ConfigureAwait(false);
            if (!found.HasSucceeded(out var foundValue) || foundValue is null) return found.PassUp<IReadOnlyList<DataStoreRecordedWrite>>();

            owned.AddRange(foundValue);
        }

        DataStoreRunWritesLog<DataStoreRunWrites>.Judging(_logger, pipelineName, runner.UserId, targets.Count, owned.Count);

        var records = new List<DataStoreRecordedWrite>();
        // One decision for each store and owning workspace: the decision reads the store's own facts (its tenant, the cross-tenant check of an override), so
        // items of two stores one workspace owns are each asked of their own store.
        foreach (var scope in owned.GroupBy(item => (item.StoreId, item.Owner.WorkspaceId)))
        {
            var permit = await Permit(scope.First(), cancellationToken).ConfigureAwait(false);
            if (!permit.HasSucceeded(out var permitValue) || permitValue is null) return permit.PassUp<IReadOnlyList<DataStoreRecordedWrite>>();

            if (permitValue.Recorded is not { } bypass) continue;

            records.AddRange(scope.Select(item => DataStoreRecordedWrite.OfRun(
                permitValue.UserId, bypass with { Owner = item.Owner }, item, pipelineName, [.. runner.Roles])));
        }

        return Result<IReadOnlyList<DataStoreRecordedWrite>>.Succeeded(records);
    }

    // The one place a run's write is permitted at an owner's scope: the decision a change of the item asks, as a run asks it (FDW-8482).
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Task<Result<DataStoreWritePermit>> Permit(DataStoreRunItem item, CancellationToken cancellationToken) =>
        _ownership.MayWriteAsRun(item.StoreId, item.Address, item.Owner, cancellationToken);

    // The owned items among what the run writes in one store, each once.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<DataStoreRunItem>>> Owned(
        string storeName, IReadOnlyList<DataStoreRunTarget> targets, CancellationToken cancellationToken)
    {
        var narrowed = new ChildNarrowing(
            typeof(DataContainerConfiguration), nameof(DataContainerConfiguration.Name),
            [.. targets.Select(target => target.ContainerName).Distinct(StringComparer.OrdinalIgnoreCase)]);
        var read = await _stores.Get(storeName, ConfigurationLevels.WholeAggregate, narrowed, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue)) return read.PassUp<IReadOnlyList<DataStoreRunItem>>();

        if (readValue is not { } store)
        {
            return Failure.From(DataStoreItemOwnershipLog<DataStoreRunWrites>.StoreNotFoundForWrite(_logger, storeName));
        }

        var owners = await _ownership.Owners(store.Id, cancellationToken).ConfigureAwait(false);
        if (!owners.HasSucceeded(out var ownersValue) || ownersValue is null) return owners.PassUp<IReadOnlyList<DataStoreRunItem>>();

        return Result<IReadOnlyList<DataStoreRunItem>>.Succeeded([.. targets.SelectMany(target => Items(store, ownersValue, target))
                .DistinctBy(item => (item.Target.Path.Id, item.Address.ContainerName?.ToUpperInvariant()))]);
    }

    // What one target is in the stored store, where an owner's scope covers it. Names are matched without regard to letter case, as the store and the container
    // are: a database reads "DBO" and "dbo" as one schema, so a run that states a path in other letters writes the same path and is judged at its owner.
    private static IEnumerable<DataStoreRunItem> Items(IDataStoreImplementationConfiguration store, DataStoreItemOwners owners, DataStoreRunTarget target)
    {
        var paths = target.PathName.Length == 0
            ? store.Paths
            : store.Paths.Where(path => string.Equals(path.Name, target.PathName, StringComparison.OrdinalIgnoreCase));
        foreach (var path in paths)
        {
            var container = path.Containers.FirstOrDefault(
                candidate => string.Equals(candidate.Name, target.ContainerName, StringComparison.OrdinalIgnoreCase));

            // Without a stated path only a recorded container is the target; with one, a table the path does not record is the path's to own.
            if (container is null && target.PathName.Length == 0) continue;

            if (owners.Of(path, container) is not { } owner) continue;

            yield return new DataStoreRunItem(
                store.Id, new DataStoreItemAddress(store.Name, path.Name, target.ContainerName), new DataStoreItemTarget(path, container), owner);
        }
    }
}
