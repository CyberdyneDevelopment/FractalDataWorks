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
    private readonly ILogger<DataStorePromotionMover> _logger;

    /// <summary>Initializes a new instance of the <see cref="DataStorePromotionMover"/> class.</summary>
    /// <param name="stores">Reads the data store and holds its placement.</param>
    /// <param name="logger">The logger.</param>
    internal DataStorePromotionMover(DataStoreConfigurationProvider stores, ILogger<DataStorePromotionMover>? logger)
    {
        _stores = stores;
        _logger = logger ?? NullLogger<DataStorePromotionMover>.Instance;
    }

    /// <inheritdoc />
    public IWorkspaceItemType Kind => WorkspaceItemTypes.ByName(DataStoreItemType.KindName);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IPreparedMove>> Prepare(PromotionMoveRequest request, CancellationToken cancellationToken = default)
    {
        WorkspacePromotionMoverLog<DataStorePromotionMover>.PreparingDataStore(_logger, request.ItemId, request.Target.Name);
        var read = await _stores.Get(request.ItemId, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure || read.IsCancelled)
            return read.PassUp<IPreparedMove>();

        return !read.HasSucceeded(out var storeValue) || storeValue is not { } store
            ? Failure.From(WorkspacePromotionMoverLog<DataStorePromotionMover>.ItemNotRead(_logger, Kind.Name, request.ItemId))
            : Result<IPreparedMove>.Succeeded(new PreparedDataStoreMove(_stores, store, request, _logger));
    }
}
