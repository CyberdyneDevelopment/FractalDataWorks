using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Workspaces.Logging;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Services.Workspaces.Promotions;

/// <summary>Reads the records of promotions from <c>workspace.WorkspacePromotion</c> through the configuration gateway (FDW-8982).</summary>
public sealed class WorkspacePromotionRecords : IWorkspacePromotionRecords
{
    private const string PromotionContainer = "WorkspacePromotion";

    private readonly IConfigurationGatewayProvider _gateways;
    private readonly string _dataStoreName;
    private readonly string _pathName;
    private readonly ILogger<WorkspacePromotionRecords> _logger;

    /// <summary>Initializes a new instance of the <see cref="WorkspacePromotionRecords"/> class.</summary>
    /// <param name="gateways">Supplies the configuration gateway the records are read through.</param>
    /// <param name="dataStoreName">The configuration connection the workspace rows live on.</param>
    /// <param name="pathName">The schema the workspace rows live in.</param>
    /// <param name="logger">The logger.</param>
    public WorkspacePromotionRecords(
        IConfigurationGatewayProvider gateways, string dataStoreName, string pathName, ILogger<WorkspacePromotionRecords>? logger = null)
    {
        _gateways = gateways;
        _dataStoreName = dataStoreName;
        _pathName = pathName;
        _logger = logger ?? NullLogger<WorkspacePromotionRecords>.Instance;
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyList<WorkspacePromotionRecord>>> Of(string resourceType, Guid resourceId, CancellationToken cancellationToken = default) =>
        Read(
            builder => builder.Where(nameof(WorkspacePromotionRow.ResourceType), resourceType).Where(nameof(WorkspacePromotionRow.ResourceId), resourceId),
            cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyList<WorkspacePromotionRecord>>> Into(Guid workspaceId, CancellationToken cancellationToken = default) =>
        Read(builder => builder.Where(nameof(WorkspacePromotionRow.WorkspaceConfigurationId), workspaceId), cancellationToken);

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyList<WorkspacePromotionRecord>>> From(Guid workspaceId, CancellationToken cancellationToken = default) =>
        Read(builder => builder.Where(nameof(WorkspacePromotionRow.FromWorkspaceId), workspaceId), cancellationToken);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<WorkspacePromotionRecord>>> Read(
        Func<QueryCommandBuilder<WorkspacePromotionRow>, QueryCommandBuilder<WorkspacePromotionRow>> narrow, CancellationToken cancellationToken)
    {
        if (_pathName.Length == 0)
            return Failure.From(WorkspacePromotionLog<WorkspacePromotionRecords>.PathNotDeclared(_logger, _dataStoreName));

        var gateway = _gateways.Get(_dataStoreName);
        if (!gateway.HasSucceeded(out var gatewayValue) || gatewayValue is not { } open)
            return gateway.PassUp<IReadOnlyList<WorkspacePromotionRecord>>();

        var query = narrow(new QueryCommandBuilder<WorkspacePromotionRow>(_dataStoreName, _pathName, PromotionContainer))
            .Where(nameof(WorkspacePromotionRow.IsCurrent), true)
            .Where(nameof(WorkspacePromotionRow.IsDeleted), false)
            .Build().Command;
        var rows = await open.Execute<IEnumerable<WorkspacePromotionRow>>(
            query, new DataStoreTarget(_dataStoreName, _pathName, PromotionContainer), useCache: false, cancellationToken).ConfigureAwait(false);
        return !rows.HasSucceeded(out var rowsValue) || rowsValue is null
            ? rows.PassUp<IReadOnlyList<WorkspacePromotionRecord>>()
            : Result<IReadOnlyList<WorkspacePromotionRecord>>.Succeeded(
                [.. rowsValue.OrderByDescending(row => row.PromotedAt).ThenByDescending(row => row.Id).Select(row => new WorkspacePromotionRecord(
                    row.Id, row.Name, row.FromWorkspaceId, row.WorkspaceConfigurationId, row.ResourceType, row.ResourceId, row.PromotedByUserId, row.PromotedAt))]);
    }
}
