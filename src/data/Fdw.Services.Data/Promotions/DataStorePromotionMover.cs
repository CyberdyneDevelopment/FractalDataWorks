using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Data.Logging;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Promotions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Data.Promotions;

/// <summary>Moves a data store from the workspace that owns it into another by making the target its owning workspace, in the unit of the promotion (FDW-8982).</summary>
/// <remarks>
/// The store keeps its Id, so its paths, containers, grants and the data sets that read it are not touched. Ownership is the placement the store's provider declares:
/// the promotion has already retired the source's owning link in the unit, so <c>Reown</c> writes the one link under the target. A store reads nothing a workspace may
/// own and makes no refusal of its own, so what stops a store moving is decided by the owner gate the promotion runs before it writes.
/// </remarks>
internal sealed class DataStorePromotionMover : IWorkspaceResourceMover
{
    private readonly DataStoreConfigurationProvider _stores;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="DataStorePromotionMover"/> class.</summary>
    /// <param name="stores">Reads the data store and holds its placement.</param>
    /// <param name="logger">The logger.</param>
    internal DataStorePromotionMover(DataStoreConfigurationProvider stores, ILogger? logger)
    {
        _stores = stores;
        _logger = logger ?? NullLogger.Instance;
    }

    /// <inheritdoc />
    public IWorkspaceResourceKind Kind => WorkspaceResourceKinds.ByName(DataStoreResourceKind.KindName);

    /// <inheritdoc />
    public async Task<IGenericResult<IPreparedMove>> Prepare(PromotionMoveRequest request, CancellationToken cancellationToken = default)
    {
        WorkspacePromotionMoverLog.PreparingDataStore(_logger, request.ItemId, request.Target.Name);
        var read = await _stores.Get(request.ItemId, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
            return read.ToNewResult<IPreparedMove>();

        return read.Value is not { } store
            ? GenericResult<IPreparedMove>.Failure(WorkspacePromotionMoverLog.ItemNotRead(_logger, Kind.Name, request.ItemId))
            : GenericResult<IPreparedMove>.Success(new PreparedDataStoreMove(_stores, store, request, _logger));
    }
}
