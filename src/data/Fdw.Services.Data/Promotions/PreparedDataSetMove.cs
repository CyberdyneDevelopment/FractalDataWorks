using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.DataSets.Abstractions;
using Fdw.Data.Options;
using Fdw.Results;
using Fdw.Services.Configuration;
using Fdw.Services.Data.Logging;
using Fdw.Services.Workspaces.Promotions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Promotions;

/// <summary>One data set's move, read and checked, waiting for the unit of the promotion (FDW-8982).</summary>
internal sealed class PreparedDataSetMove : IPreparedMove
{
    private readonly DataSetConfigurationProvider _dataSets;
    private readonly IDataSetImplementationConfiguration _dataSet;
    private readonly PromotionMoveRequest _request;
    private readonly ILogger<DataSetPromotionMover> _logger;

    /// <summary>Initializes a new instance of the <see cref="PreparedDataSetMove"/> class.</summary>
    /// <param name="dataSets">Writes the data set.</param>
    /// <param name="dataSet">The data set, as read whole and checked by <see cref="DataSetConfigurationProvider.Prepare"/>; the same instance is written.</param>
    /// <param name="request">The item and the two workspaces.</param>
    /// <param name="reaches">What the data set reads.</param>
    /// <param name="refusals">What the data set refuses of its own move.</param>
    /// <param name="logger">The logger.</param>
    internal PreparedDataSetMove(
        DataSetConfigurationProvider dataSets, IDataSetImplementationConfiguration dataSet, PromotionMoveRequest request,
        IReadOnlyList<PromotionDependency> reaches, IReadOnlyList<Result> refusals, ILogger<DataSetPromotionMover> logger)
    {
        _dataSets = dataSets;
        _dataSet = dataSet;
        _request = request;
        Reaches = reaches;
        Refusals = refusals;
        _logger = logger;
    }

    /// <inheritdoc />
    public string Label => _dataSet.Name;

    /// <inheritdoc />
    public IReadOnlyList<PromotionDependency> Reaches { get; }

    /// <inheritdoc />
    public IReadOnlyList<Result> Refusals { get; }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Move(ConfigurationWriteScope unit, CancellationToken cancellationToken = default)
    {
        WorkspacePromotionMoverLog<DataSetPromotionMover>.MovingDataSet(_logger, _dataSet.Name, _request.Target.Name);
        DataSetOwners.Set((IOwnedDataSetConfiguration)_dataSet, new DataSetOwner(DataOptionOwnerKinds.Workspace.Name, _request.Target.Id));
        return _dataSets.Update(_dataSet, _dataSet.Domain, _dataSet.Implementation, _dataSet.Name, unit, cancellationToken);
    }
}
