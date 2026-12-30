using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Services.Connections;
using Fdw.Data.DataSets;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.Options;
using Fdw.Results;
using Fdw.Services.Abstractions;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Logging;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Promotions;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Promotions;

/// <summary>Moves a data set from the workspace that owns it into another by writing the target as its owner, in the unit of the promotion (FDW-8982).</summary>
/// <remarks>
/// <para>
/// The data set keeps its Id, so its versions, lineage, tags and grants, which key on the Id, are not touched; a variation keeps reading through its
/// <c>BaseDataSetId</c> and stays with its own owner. The owner pair is written through the one place that writes it (<see cref="DataSetOwners.Set"/>) and the data
/// set is updated in the unit, so <see cref="DataSetConfigurationProvider.Written"/> makes the target's owning link agree with the pair.
/// </para>
/// <para>
/// What the data set reads is asked of its kind (<see cref="IDataSetType.Reads"/>); the mover lists every data set and data store reached and leaves it to the promotion
/// to judge which of them the source owns. The columns of its sources are checked while the move is prepared, before the unit opens (FDW-8596).
/// </para>
/// </remarks>
internal sealed class DataSetPromotionMover : IWorkspaceResourceMover
{
    private readonly DataSetConfigurationProvider _dataSets;
    private readonly IDataStoreConfigurationProvider _stores;
    private readonly IAuthenticationContextAccessor _accessor;
    private readonly ILogger<DataSetPromotionMover> _logger;
    private readonly Dictionary<string, Result<IDataStoreImplementationConfiguration>> _storesRead = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Initializes a new instance of the <see cref="DataSetPromotionMover"/> class.</summary>
    /// <param name="dataSets">Reads and writes the data set.</param>
    /// <param name="stores">Finds the data stores a data set reads.</param>
    /// <param name="accessor">The caller's authentication context.</param>
    /// <param name="logger">The logger.</param>
    internal DataSetPromotionMover(
        DataSetConfigurationProvider dataSets, IDataStoreConfigurationProvider stores, IAuthenticationContextAccessor accessor, ILogger<DataSetPromotionMover>? logger)
    {
        _dataSets = dataSets;
        _stores = stores;
        _accessor = accessor;
        _logger = logger ?? NullLogger<DataSetPromotionMover>.Instance;
    }

    /// <inheritdoc />
    public IWorkspaceItemType Kind => WorkspaceItemTypes.ByName("DataSet");

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IPreparedMove>> Prepare(PromotionMoveRequest request, CancellationToken cancellationToken = default)
    {
        WorkspacePromotionMoverLog<DataSetPromotionMover>.PreparingDataSet(_logger, request.ItemId, request.Target.Name);
        var read = await _dataSets.Get(request.ItemId, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.IsCancelled)
            return read.PassUp<IPreparedMove>();

        if (!read.HasSucceeded(out var readValue) || readValue is not { } dataSet)
            return Failure.From(WorkspacePromotionMoverLog<DataSetPromotionMover>.ItemNotRead(_logger, Kind.Name, request.ItemId));

        var reaches = await Reaches(dataSet, cancellationToken).ConfigureAwait(false);
        if (!reaches.HasSucceeded(out var reachesValue) || reachesValue is not { } reached)
            return reaches.PassUp<IPreparedMove>();

        var prepared = await _dataSets.Prepare(dataSet, cancellationToken).ConfigureAwait(false);
        if (!prepared.IsSuccess)
            return prepared.PassUp<IPreparedMove>();

        return Result<IPreparedMove>.Succeeded(new PreparedDataSetMove(_dataSets, dataSet, request, reached, Refusals(dataSet, request, _accessor, _logger), _logger));
    }

    // The refusals the data set makes of its own move: it is stored as owned by the source, and the caller may update it. Static, with what it reads passed in, so a test
    // states the stored owner and the caller's permissions without a data set provider (FDW-8982).
    internal static List<Result> Refusals(
        IDataSetImplementationConfiguration dataSet, PromotionMoveRequest request, IAuthenticationContextAccessor accessor, ILogger<DataSetPromotionMover> logger)
    {
        List<Result> refusals = [];
        if (dataSet is not IOwnedDataSetConfiguration)
            refusals.Add(Failure.From(WorkspacePromotionMoverLog<DataSetPromotionMover>.HoldsNoOwner(logger, dataSet.Name, dataSet.Implementation)));
        else if (dataSet.OwnerOrNone() is not { } owner
            || !ReferenceEquals(DataOptionOwnerKinds.ByName(owner.Kind), DataOptionOwnerKinds.Workspace)
            || owner.Id != request.Source.Id)
        {
            refusals.Add(Failure.From(
                WorkspacesResultCodes.ByName("PromotionOwnerNotReconciled"), logger,
                ResultDetails.Create("kind", DataSetItemType.KindName, "label", dataSet.Name, "name", request.Source.Name)
                    .With("owner", dataSet.OwnerOrNone() is { } stored ? stored.Id.ToString("D", CultureInfo.InvariantCulture) : string.Empty)));
        }

        if (!MayUpdate(accessor, dataSet.Id))
        {
            refusals.Add(Failure.From(
                WorkspacesResultCodes.ByName("DataSetUpdateNotPermitted"), logger,
                ResultDetails.Create("label", dataSet.Name, "name", request.Source.Name)));
        }

        return refusals;
    }

    // The update route asks datasets:write; this asks that same action on this data set, which datasets:write, datasets:*, *:* and a grant on this one data set all cover, as PermissionCoverage decides.
    private static bool MayUpdate(IAuthenticationContextAccessor accessor, Guid dataSetId) =>
        accessor.Current is { } caller
        && PermissionCoverage.Covers(caller.Permissions, string.Create(CultureInfo.InvariantCulture, $"datasets/{dataSetId:D}:write"));

    // The container a read names by store, path and name, as a dependency by its Id; a store is read once for the mover, which is scoped to one request, however many containers of it are read; a successful null when there is no such container, which nobody owns.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<PromotionDependency?>> ContainerReached(DataSetReachedContainer reached, CancellationToken cancellationToken)
    {
        if (!_storesRead.TryGetValue(reached.DataStore, out var store))
        {
            store = await _stores.Get(reached.DataStore, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
            _storesRead[reached.DataStore] = store;
        }

        if (store.IsFailure || store.IsCancelled)
            return FailureCategory.IsMissing(store) ? Result<PromotionDependency?>.NoValue() : store.PassUp<PromotionDependency?>();

        if (!store.HasSucceeded(out var storeValue) || storeValue is not { } read || read.Paths.FirstOrDefault(path => string.Equals(path.Name, reached.Path, StringComparison.OrdinalIgnoreCase)) is not { } reachedPath)
            return Result<PromotionDependency?>.NoValue();

        return reachedPath.Containers.FirstOrDefault(found => string.Equals(found.Name, reached.Container, StringComparison.OrdinalIgnoreCase)) is { } container
            ? Result<PromotionDependency?>.Succeeded(new PromotionDependency(WorkspaceItemTypes.ByName(DataContainerItemType.KindName), container.Id, container.Name))
            : Result<PromotionDependency?>.NoValue();
    }

    // Every data set, and every data store with or without a container, that a read through this data set reaches, by Id. One that is not there is not owned by anyone.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<PromotionDependency>>> Reaches(IDataSetImplementationConfiguration dataSet, CancellationToken cancellationToken)
    {
        var reads = ReadsOf(dataSet);
        if (reads.IsFailure || reads.IsCancelled)
            return reads.PassUp<IReadOnlyList<PromotionDependency>>();

        return reads.HasSucceeded(out var reach) && reach is { } found
            ? await Reached(found, cancellationToken).ConfigureAwait(false)
            : Result<IReadOnlyList<PromotionDependency>>.Succeeded([]);
    }

    // What a run of this data set reads, as its data set type states it; null when a run does not use what it reads. A type that is not registered is refused.
    // Why a method of its own: FDW007, so Reaches stays under the complexity threshold.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private Result<DataSetReach?> ReadsOf(IDataSetImplementationConfiguration dataSet)
    {
        var kind = DataSetTypes.ByName(dataSet.Implementation);
        if (ReferenceEquals(kind, DataSetTypes.NotFound))
        {
            return Failure.From(
                DataGatewayLogger<DataSetPromotionMover>.DataSetNotFound(_logger, dataSet.Name, $"DataSet strategy type '{dataSet.Implementation}' is not a registered DataSetTypes member"));
        }

        var reach = kind.Reads(dataSet, _logger);
        if (!reach.HasSucceeded(out var reachValue))
            return reach.PassUp<DataSetReach?>();

        return reachValue is { RunUsesIt: true } reads ? Result<DataSetReach?>.Succeeded(reads) : Result<DataSetReach?>.NoValue();
    }

    // The data sets, data stores and containers a read reaches, in that order; the first failed read is passed up as it was given.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<PromotionDependency>>> Reached(DataSetReach reads, CancellationToken cancellationToken)
    {
        var dataSets = await DataSetsReached(reads, cancellationToken).ConfigureAwait(false);
        if (!dataSets.HasSucceeded(out var setsValue) || setsValue is not { } sets)
            return dataSets;

        var stores = await DataStoresReached(reads, cancellationToken).ConfigureAwait(false);
        if (!stores.HasSucceeded(out var heldValue) || heldValue is not { } held)
            return stores;

        var containers = await ContainersReached(reads, cancellationToken).ConfigureAwait(false);
        if (!containers.HasSucceeded(out var inStoresValue) || inStoresValue is not { } inStores)
            return containers;

        return Result<IReadOnlyList<PromotionDependency>>.Succeeded([.. sets, .. held, .. inStores]);
    }

    // The data sets a read reaches, by Id; one that is not there is not owned by anyone, and any other failed read is passed up as it was given.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<PromotionDependency>>> DataSetsReached(DataSetReach reads, CancellationToken cancellationToken)
    {
        List<PromotionDependency> found = [];
        foreach (var name in reads.DataSets.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var reached = await _dataSets.Get(name, cancellationToken).ConfigureAwait(false);
            if (reached.IsFailure || reached.IsCancelled)
            {
                if (FailureCategory.IsMissing(reached))
                    continue;

                return reached.PassUp<IReadOnlyList<PromotionDependency>>();
            }

            if (reached.HasSucceeded(out var reachedSet) && reachedSet is { } foundSet)
                found.Add(new PromotionDependency(Kind, foundSet.Id, foundSet.Name));
        }

        return Result<IReadOnlyList<PromotionDependency>>.Succeeded(found);
    }

    // The data stores a read reaches, named or holding a container it reads, by Id; one that is not there is not owned by anyone, and any other failed read is passed up.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<PromotionDependency>>> DataStoresReached(DataSetReach reads, CancellationToken cancellationToken)
    {
        List<PromotionDependency> found = [];
        foreach (var name in reads.DataStores.Concat(reads.Containers.Select(container => container.DataStore)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var reached = await _stores.Get(name, cancellationToken).ConfigureAwait(false);
            if (reached.IsFailure || reached.IsCancelled)
            {
                if (FailureCategory.IsMissing(reached))
                    continue;

                return reached.PassUp<IReadOnlyList<PromotionDependency>>();
            }

            if (reached.HasSucceeded(out var reachedValue) && reachedValue is { } reachedStore)
                found.Add(new PromotionDependency(WorkspaceItemTypes.ByName(DataStoreItemType.KindName), reachedStore.Id, reachedStore.Name));
        }

        return Result<IReadOnlyList<PromotionDependency>>.Succeeded(found);
    }

    // The containers a read reaches, by Id; one that is not there is not owned by anyone.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<PromotionDependency>>> ContainersReached(DataSetReach reads, CancellationToken cancellationToken)
    {
        List<PromotionDependency> found = [];
        foreach (var reached in reads.Containers.Distinct())
        {
            var container = await ContainerReached(reached, cancellationToken).ConfigureAwait(false);
            if (container.IsFailure || container.IsCancelled)
                return container.PassUp<IReadOnlyList<PromotionDependency>>();

            if (container.HasSucceeded(out var containerValue) && containerValue is { } reachedContainer)
                found.Add(reachedContainer);
        }

        return Result<IReadOnlyList<PromotionDependency>>.Succeeded(found);
    }
}
