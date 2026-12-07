using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Logging;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Promotions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Promotions;

/// <summary>Moves a path or a container of a shared data store from the workspace that owns it into another, in the unit of the promotion (FDW-8983).</summary>
/// <remarks>
/// <para>
/// One class serves both kinds, each registered with its own kind, the way to find the item and the statement of what it sits in: nothing here compares a kind's name. Whether the source owns what is reached is the promotion's to judge. The item keeps its Id, so
/// the data sets that read it, its grants and its descriptions are not touched; only the owning link changes. The promotion has already retired the source's
/// owning link in the unit, so <c>Reown</c> writes the one link under the target.
/// </para>
/// <para>
/// The lend rules are asked unchanged: a change of the item is decided where its writes are decided (<see cref="IDataStoreItemOwnership.MayWrite"/>), and a refusal
/// of it is a refusal of the move that carries its own code. The two workspaces and the owner gate are asked by the promotion itself. A container reaches its path
/// and a path reaches its store, so a container or path moved without what it sits in is refused when the source owns that (<c>PromotionDependencyLeftBehind</c>).
/// </para>
/// </remarks>
internal sealed class DataStoreItemPromotionMover : IWorkspaceResourceMover
{
    private readonly string _kindName;
    private readonly Func<Guid, CancellationToken, Task<IGenericResult<DataStoreItemLocation?>>> _find;
    private readonly Func<DataStoreItemLocation, PromotionDependency> _reaches;
    private readonly IConfigurationPlacement _placement;
    private readonly IDataStoreItemOwnership _ownership;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="DataStoreItemPromotionMover"/> class.</summary>
    /// <param name="kindName">The kind it moves: <see cref="DataPathResourceKind.KindName"/> or <see cref="DataContainerResourceKind.KindName"/>.</param>
    /// <param name="find">Finds the item of the kind by its Id: the locator's <c>FindPath</c> or <c>FindContainer</c>, as the host registers the kind.</param>
    /// <param name="reaches">States what the item of the kind sits in: <see cref="DataStoreItemLocation.ReachedByPath"/> or <see cref="DataStoreItemLocation.ReachedByContainer"/>.</param>
    /// <param name="placement">Writes the owning link of an item.</param>
    /// <param name="ownership">Decides whether the caller may change the item, and records a lend that is a bypass.</param>
    /// <param name="logger">The logger.</param>
    internal DataStoreItemPromotionMover(
        string kindName,
        Func<Guid, CancellationToken, Task<IGenericResult<DataStoreItemLocation?>>> find,
        Func<DataStoreItemLocation, PromotionDependency> reaches,
        IConfigurationPlacement placement,
        IDataStoreItemOwnership ownership,
        ILogger? logger)
    {
        _kindName = kindName;
        _find = find;
        _reaches = reaches;
        _placement = placement;
        _ownership = ownership;
        _logger = logger ?? NullLogger.Instance;
    }

    /// <inheritdoc />
    public IWorkspaceResourceKind Kind => WorkspaceResourceKinds.ByName(_kindName);

    /// <inheritdoc />
    public async Task<IGenericResult<IPreparedMove>> Prepare(PromotionMoveRequest request, CancellationToken cancellationToken = default)
    {
        WorkspacePromotionMoverLog.PreparingDataStoreItem(_logger, _kindName, request.ItemId, request.Target.Name);
        var located = await _find(request.ItemId, cancellationToken).ConfigureAwait(false);
        if (located.IsFailure)
            return located.ToNewResult<IPreparedMove>();

        if (located.Value is not { } location)
            return GenericResult<IPreparedMove>.Failure(WorkspacePromotionMoverLog.ItemNotRead(_logger, _kindName, request.ItemId));

        var owners = await _ownership.Owners(location.Store.Id, cancellationToken).ConfigureAwait(false);
        if (owners.IsFailure || owners.Value is not { } held)
            return owners.ToNewResult<IPreparedMove>();

        var permitted = await _ownership.MayWrite(location.Store.Id, location.Address, held.Of(location.Path, location.Container), cancellationToken).ConfigureAwait(false);
        if (permitted.IsFailure && !FailureCategory.IsForbidden(permitted))
            return permitted.ToNewResult<IPreparedMove>();

        // A refusal by the lend rule is the move's own refusal, judged with the others; the move then holds no permit, as PreparedDataStoreItemMove states.
        IReadOnlyList<IGenericResult> refusals = permitted.IsFailure ? [permitted] : [];
        return GenericResult<IPreparedMove>.Success(new PreparedDataStoreItemMove(
            _kindName, _placement, _ownership, location, request, permitted.IsSuccess ? permitted.Value : null, [_reaches(location)], refusals, _logger));
    }
}
