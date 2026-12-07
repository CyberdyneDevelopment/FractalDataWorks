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
    private readonly ILogger _logger;
    private readonly Dictionary<string, IGenericResult<IDataStoreImplementationConfiguration>> _storesRead = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Initializes a new instance of the <see cref="DataSetPromotionMover"/> class.</summary>
    /// <param name="dataSets">Reads and writes the data set.</param>
    /// <param name="stores">Finds the data stores a data set reads.</param>
    /// <param name="accessor">The caller's authentication context.</param>
    /// <param name="logger">The logger.</param>
    internal DataSetPromotionMover(
        DataSetConfigurationProvider dataSets, IDataStoreConfigurationProvider stores, IAuthenticationContextAccessor accessor, ILogger? logger)
    {
        _dataSets = dataSets;
        _stores = stores;
        _accessor = accessor;
        _logger = logger ?? NullLogger.Instance;
    }

    /// <inheritdoc />
    public IWorkspaceResourceKind Kind => WorkspaceResourceKinds.ByName("DataSet");

    /// <inheritdoc />
    public async Task<IGenericResult<IPreparedMove>> Prepare(PromotionMoveRequest request, CancellationToken cancellationToken = default)
    {
        WorkspacePromotionMoverLog.PreparingDataSet(_logger, request.ItemId, request.Target.Name);
        var read = await _dataSets.Get(request.ItemId, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
            return read.ToNewResult<IPreparedMove>();

        if (read.Value is not { } dataSet)
            return GenericResult<IPreparedMove>.Failure(WorkspacePromotionMoverLog.ItemNotRead(_logger, Kind.Name, request.ItemId));

        var reaches = await Reaches(dataSet, cancellationToken).ConfigureAwait(false);
        if (reaches.IsFailure || reaches.Value is not { } reached)
            return reaches.ToNewResult<IPreparedMove>();

        var prepared = await _dataSets.Prepare(dataSet, cancellationToken).ConfigureAwait(false);
        if (prepared.IsFailure)
            return prepared.ToNewResult<IPreparedMove>();

        return GenericResult<IPreparedMove>.Success(new PreparedDataSetMove(_dataSets, dataSet, request, reached, Refusals(dataSet, request, _accessor, _logger), _logger));
    }

    // The refusals the data set makes of its own move: it is stored as owned by the source, and the caller may update it. Static, with what it reads passed in, so a test
    // states the stored owner and the caller's permissions without a data set provider (FDW-8982).
    internal static List<IGenericResult> Refusals(
        IDataSetImplementationConfiguration dataSet, PromotionMoveRequest request, IAuthenticationContextAccessor accessor, ILogger logger)
    {
        List<IGenericResult> refusals = [];
        if (dataSet is not IOwnedDataSetConfiguration)
            refusals.Add(GenericResult.Failure(WorkspacePromotionMoverLog.HoldsNoOwner(logger, dataSet.Name, dataSet.Implementation)));
        else if (dataSet.OwnerOrNone() is not { } owner
            || !ReferenceEquals(DataOptionOwnerKinds.ByName(owner.Kind), DataOptionOwnerKinds.Workspace)
            || owner.Id != request.Source.Id)
        {
            refusals.Add(GenericResult.Failure(
                WorkspacesResultCodes.ByName("PromotionOwnerNotReconciled"), logger,
                ResultDetails.Create("kind", DataSetResourceKind.KindName, "label", dataSet.Name, "name", request.Source.Name)
                    .With("owner", dataSet.OwnerOrNone() is { } stored ? stored.Id.ToString("D", CultureInfo.InvariantCulture) : string.Empty)));
        }

        if (!MayUpdate(accessor, dataSet.Id))
        {
            refusals.Add(GenericResult.Failure(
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
    private async Task<IGenericResult<PromotionDependency?>> ContainerReached(DataSetReachedContainer reached, CancellationToken cancellationToken)
    {
        if (!_storesRead.TryGetValue(reached.DataStore, out var store))
        {
            store = await _stores.Get(reached.DataStore, ConfigurationLevels.WholeAggregate, ConfigurationReadOptions.WithoutFilledMembers, cancellationToken).ConfigureAwait(false);
            _storesRead[reached.DataStore] = store;
        }

        if (store.IsFailure)
            return FailureCategory.IsMissing(store) ? GenericResult<PromotionDependency?>.Success(null) : store.ToNewResult<PromotionDependency?>();

        if (store.Value is not { } read || read.Paths.FirstOrDefault(path => string.Equals(path.Name, reached.Path, StringComparison.OrdinalIgnoreCase)) is not { } reachedPath)
            return GenericResult<PromotionDependency?>.Success(null);

        return GenericResult<PromotionDependency?>.Success(
            reachedPath.Containers.FirstOrDefault(found => string.Equals(found.Name, reached.Container, StringComparison.OrdinalIgnoreCase)) is { } container
                ? new PromotionDependency(WorkspaceResourceKinds.ByName(DataContainerResourceKind.KindName), container.Id, container.Name)
                : null);
    }

    // Every data set, and every data store with or without a container, that a read through this data set reaches, by Id. One that is not there is not owned by anyone.
    private async Task<IGenericResult<IReadOnlyList<PromotionDependency>>> Reaches(IDataSetImplementationConfiguration dataSet, CancellationToken cancellationToken)
    {
        var reads = ReadsOf(dataSet);
        if (reads.IsFailure)
            return reads.ToNewResult<IReadOnlyList<PromotionDependency>>();

        return reads.Value is { } reach
            ? await Reached(reach, cancellationToken).ConfigureAwait(false)
            : GenericResult<IReadOnlyList<PromotionDependency>>.Success([]);
    }

    // What a run of this data set reads, as its data set type states it; null when a run does not use what it reads. A type that is not registered is refused.
    // Why a method of its own: FDW007, so Reaches stays under the complexity threshold.
    private IGenericResult<DataSetReach?> ReadsOf(IDataSetImplementationConfiguration dataSet)
    {
        var kind = DataSetTypes.ByName(dataSet.Implementation);
        if (ReferenceEquals(kind, DataSetTypes.NotFound))
        {
            return GenericResult<DataSetReach?>.Failure(
                DataGatewayLogger.DataSetNotFound(_logger, dataSet.Name, $"DataSet strategy type '{dataSet.Implementation}' is not a registered DataSetTypes member"));
        }

        var reach = kind.Reads(dataSet, _logger);
        if (reach.IsFailure)
            return reach.ToNewResult<DataSetReach?>();

        return GenericResult<DataSetReach?>.Success(reach.Value is { RunUsesIt: true } reads ? reads : null);
    }

    // The data sets, data stores and containers a read reaches, in that order; the first failed read is passed up as it was given.
    private async Task<IGenericResult<IReadOnlyList<PromotionDependency>>> Reached(DataSetReach reads, CancellationToken cancellationToken)
    {
        var dataSets = await DataSetsReached(reads, cancellationToken).ConfigureAwait(false);
        if (dataSets.IsFailure || dataSets.Value is not { } sets)
            return dataSets;

        var stores = await DataStoresReached(reads, cancellationToken).ConfigureAwait(false);
        if (stores.IsFailure || stores.Value is not { } held)
            return stores;

        var containers = await ContainersReached(reads, cancellationToken).ConfigureAwait(false);
        if (containers.IsFailure || containers.Value is not { } inStores)
            return containers;

        return GenericResult<IReadOnlyList<PromotionDependency>>.Success([.. sets, .. held, .. inStores]);
    }

    // The data sets a read reaches, by Id; one that is not there is not owned by anyone, and any other failed read is passed up as it was given.
    private async Task<IGenericResult<IReadOnlyList<PromotionDependency>>> DataSetsReached(DataSetReach reads, CancellationToken cancellationToken)
    {
        List<PromotionDependency> found = [];
        foreach (var name in reads.DataSets.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var reached = await _dataSets.Get(name, cancellationToken).ConfigureAwait(false);
            if (reached.IsFailure)
            {
                if (FailureCategory.IsMissing(reached))
                    continue;

                return reached.ToNewResult<IReadOnlyList<PromotionDependency>>();
            }

            if (reached.IsSuccess && reached.Value is { } reachedSet)
                found.Add(new PromotionDependency(Kind, reachedSet.Id, reachedSet.Name));
        }

        return GenericResult<IReadOnlyList<PromotionDependency>>.Success(found);
    }

    // The data stores a read reaches, named or holding a container it reads, by Id; one that is not there is not owned by anyone, and any other failed read is passed up.
    private async Task<IGenericResult<IReadOnlyList<PromotionDependency>>> DataStoresReached(DataSetReach reads, CancellationToken cancellationToken)
    {
        List<PromotionDependency> found = [];
        foreach (var name in reads.DataStores.Concat(reads.Containers.Select(container => container.DataStore)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var reached = await _stores.Get(name, cancellationToken).ConfigureAwait(false);
            if (reached.IsFailure)
            {
                if (FailureCategory.IsMissing(reached))
                    continue;

                return reached.ToNewResult<IReadOnlyList<PromotionDependency>>();
            }

            if (reached.IsSuccess && reached.Value is { } reachedStore)
                found.Add(new PromotionDependency(WorkspaceResourceKinds.ByName(DataStoreResourceKind.KindName), reachedStore.Id, reachedStore.Name));
        }

        return GenericResult<IReadOnlyList<PromotionDependency>>.Success(found);
    }

    // The containers a read reaches, by Id; one that is not there is not owned by anyone.
    private async Task<IGenericResult<IReadOnlyList<PromotionDependency>>> ContainersReached(DataSetReach reads, CancellationToken cancellationToken)
    {
        List<PromotionDependency> found = [];
        foreach (var reached in reads.Containers.Distinct())
        {
            var container = await ContainerReached(reached, cancellationToken).ConfigureAwait(false);
            if (container.IsFailure)
                return container.ToNewResult<IReadOnlyList<PromotionDependency>>();

            if (container.Value is { } reachedContainer)
                found.Add(reachedContainer);
        }

        return GenericResult<IReadOnlyList<PromotionDependency>>.Success(found);
    }
}
