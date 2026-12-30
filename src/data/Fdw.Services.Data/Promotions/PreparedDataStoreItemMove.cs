using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Logging;
using Fdw.Services.Workspaces.Promotions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Promotions;

/// <summary>One path's or container's move, read and judged, waiting for the unit of the promotion (FDW-8983).</summary>
internal sealed class PreparedDataStoreItemMove : IPreparedMove
{
    private readonly string _kindName;
    private readonly IConfigurationPlacement _placement;
    private readonly IDataStoreItemOwnership _ownership;
    private readonly DataStoreItemLocation _location;
    private readonly PromotionMoveRequest _request;
    private readonly DataStoreWritePermit? _permit;
    private readonly ILogger<DataStoreItemPromotionMover> _logger;

    /// <summary>Initializes a new instance of the <see cref="PreparedDataStoreItemMove"/> class.</summary>
    /// <param name="kindName">The kind of the item.</param>
    /// <param name="placement">Writes the owning link of the item.</param>
    /// <param name="ownership">Records a lend that is a bypass.</param>
    /// <param name="location">Where the item is.</param>
    /// <param name="request">The item and the two workspaces.</param>
    /// <param name="permit">What allowed the change of the item; null when the lend rule refused it.</param>
    /// <param name="reaches">What the item sits in.</param>
    /// <param name="refusals">What the lend rule refused.</param>
    /// <param name="logger">The logger.</param>
    internal PreparedDataStoreItemMove(
        string kindName, IConfigurationPlacement placement, IDataStoreItemOwnership ownership, DataStoreItemLocation location,
        PromotionMoveRequest request, DataStoreWritePermit? permit, IReadOnlyList<PromotionDependency> reaches, IReadOnlyList<Result> refusals, ILogger<DataStoreItemPromotionMover> logger)
    {
        _kindName = kindName;
        _placement = placement;
        _ownership = ownership;
        _location = location;
        _request = request;
        _permit = permit;
        Reaches = reaches;
        Refusals = refusals;
        _logger = logger;
    }

    /// <inheritdoc />
    public string Label => _location.Container is { } container ? container.Name : _location.Path.Name;

    /// <inheritdoc />
    public IReadOnlyList<PromotionDependency> Reaches { get; }

    /// <inheritdoc />
    public IReadOnlyList<Result> Refusals { get; }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Move(ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        WorkspacePromotionMoverLog<DataStoreItemPromotionMover>.MovingDataStoreItem(_logger, _kindName, Label, _request.Target.Name);
        if (_permit is { Recorded: not null } permit)
        {
            var recorded = await _ownership.RecordLend(_location.Store.Id, _location.Address, _location.Path, _location.Container, _request.Target, permit, cancellationToken)
                .ConfigureAwait(false);
            if (!recorded.IsSuccess) return recorded;
        }

        var id = _location.Container is { } container ? container.Id : _location.Path.Id;
        return await _placement.Reown(new PlacementRequest(_kindName, id, Label), _request.Target.Id, unit, cancellationToken).ConfigureAwait(false);
    }
}
