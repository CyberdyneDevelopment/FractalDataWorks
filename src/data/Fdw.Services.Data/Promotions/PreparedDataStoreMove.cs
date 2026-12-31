using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Services.Connections;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Logging;
using Fdw.Services.Workspaces.Promotions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Promotions;

/// <summary>One data store's move, read and ready for the unit of the promotion (FDW-8982).</summary>
internal sealed class PreparedDataStoreMove : IPreparedMove
{
    private readonly DataStoreConfigurationProvider _stores;
    private readonly IDataStoreImplementationConfiguration _store;
    private readonly PromotionMoveRequest _request;
    private readonly ILogger<DataStorePromotionMover> _logger;

    /// <summary>Initializes a new instance of the <see cref="PreparedDataStoreMove"/> class.</summary>
    /// <param name="stores">Holds the placement that owns the store.</param>
    /// <param name="store">The data store.</param>
    /// <param name="request">The item and the two workspaces.</param>
    /// <param name="logger">The logger.</param>
    internal PreparedDataStoreMove(
        DataStoreConfigurationProvider stores, IDataStoreImplementationConfiguration store, PromotionMoveRequest request, ILogger<DataStorePromotionMover> logger)
    {
        _stores = stores;
        _store = store;
        _request = request;
        _logger = logger;
    }

    /// <inheritdoc />
    public string Label => _store.Name;

    /// <inheritdoc />
    public IReadOnlyList<PromotionDependency> Reaches { get; } = [];

    /// <inheritdoc />
    public IReadOnlyList<Result> Refusals { get; } = [];

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Move(ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        WorkspacePromotionMoverLog<DataStorePromotionMover>.MovingDataStore(_logger, _store.Name, _request.Target.Name);
        return _stores.Placement.Reown(new PlacementRequest(_stores.PlacementKind, _store.Id, _store.Name), _request.Target.Id, unit, cancellationToken);
    }
}
