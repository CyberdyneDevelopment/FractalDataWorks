using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Results;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Data.Logging;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Data.Visibility;

/// <summary>
/// The visibility group that stands for a set of organizations, and the organizations a group stands for. A set that no group stands for yet gets a group of its own;
/// a set that one does reuses it, so the table keeps one group per combination.
/// </summary>
internal sealed class VisibilityGroups
{
    /// <summary>The schema of the visibility groups.</summary>
    public const string PathName = "security";

    /// <summary>The container of the visibility groups.</summary>
    public const string ContainerName = "VisibilityGroup";

    private readonly IConfigurationGatewayProvider _gateways;
    private readonly string _dataStoreName;
    private readonly DataStoreTarget _target;
    private readonly ILogger<VisibilityGroups> _logger;

    public VisibilityGroups(IConfigurationGatewayProvider gateways, string dataStoreName, ILogger<VisibilityGroups> logger)
    {
        _gateways = gateways;
        _dataStoreName = dataStoreName;
        _target = new DataStoreTarget(dataStoreName, PathName, ContainerName);
        _logger = logger;
    }

    /// <summary>The group that stands for exactly these organizations, made when none does; null for no organizations.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<Guid?>> Of(IReadOnlyCollection<Guid> organizationIds, CancellationToken cancellationToken)
    {
        var wanted = organizationIds.ToHashSet();
        if (wanted.Count == 0) return Result<Guid?>.NoValue();

        var read = await Current(cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var current) || current is null) return read.PassUp<Guid?>();

        var existing = current
            .Where(row => string.Equals(row.GroupType, VisibilityGroupRow.OrgGroupType, StringComparison.Ordinal))
            .GroupBy(row => row.GroupId)
            .FirstOrDefault(group => group.All(row => row.OrgId is { } org && wanted.Contains(org)) && group.Select(row => row.OrgId).Distinct().Count() == wanted.Count);
        if (existing is not null) return Result<Guid?>.Succeeded(existing.Key);

        var groupId = Guid.CreateVersion7();
        var gateway = _gateways.Get(_dataStoreName);
        if (!gateway.HasSucceeded(out var platform) || platform is null) return gateway.Caused(DataStoreVisibilityLog<VisibilityGroups>.GroupNotMade(_logger, groupId, gateway.NoValueReason().Message)).PassUp<Guid?>();

        var rows = wanted.Select(org => new VisibilityGroupRow { GroupId = groupId, OrgId = org }).ToList();
        var made = await platform.Execute<int>(new InsertCommand<VisibilityGroupRow>(rows), _target, cancellationToken).ConfigureAwait(false);
        if (made.IsCancelled) return made.PassUp<Guid?>();
        if (made.IsFailure) return made.Caused(DataStoreVisibilityLog<VisibilityGroups>.GroupNotMade(_logger, groupId, made.FailureReason().Message)).PassUp<Guid?>();

        DataStoreVisibilityLog<VisibilityGroups>.GroupMade(_logger, groupId, rows.Count);
        return Result<Guid?>.Succeeded(groupId);
    }

    /// <summary>The organizations a group stands for; none for no group.</summary>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<Guid>>> OrganizationsOf(Guid? groupId, CancellationToken cancellationToken)
    {
        if (groupId is not { } id) return Result<IReadOnlyList<Guid>>.Succeeded([]);

        var read = await Current(cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var current) || current is null) return read.PassUp<IReadOnlyList<Guid>>();

        IReadOnlyList<Guid> organizations = [.. current.Where(row => row.GroupId == id && row.OrgId is not null).Select(row => row.OrgId!.Value).Distinct()];
        return Result<IReadOnlyList<Guid>>.Succeeded(organizations);
    }

    // Every current group row: the table holds one row per organization of each combination in use, so it is small.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<VisibilityGroupRow>>> Current(CancellationToken cancellationToken)
    {
        var gateway = _gateways.Get(_dataStoreName);
        if (!gateway.HasSucceeded(out var platform) || platform is null) return gateway.Caused(DataStoreVisibilityLog<VisibilityGroups>.GroupsNotRead(_logger, gateway.NoValueReason().Message)).PassUp<IReadOnlyList<VisibilityGroupRow>>();

        var command = new QueryCommand<VisibilityGroupRow>
        {
            Filter = new FilterExpression
            {
                Root = new FilterGroup
                {
                    Operator = LogicalOperator.And,
                    Nodes =
                    [
                        new FilterCondition { PropertyName = nameof(VisibilityGroupRow.IsCurrent), Operator = FilterOperators.ByName("Equal"), Value = true },
                        new FilterCondition { PropertyName = nameof(VisibilityGroupRow.IsDeleted), Operator = FilterOperators.ByName("Equal"), Value = false },
                    ],
                },
            },
        };
        var rows = await platform.Execute<IEnumerable<VisibilityGroupRow>>(command, _target, useCache: false, cancellationToken).ConfigureAwait(false);
        if (rows.IsCancelled) return rows.PassUp<IReadOnlyList<VisibilityGroupRow>>();

        return rows.HasSucceeded(out var found)
            ? Result<IReadOnlyList<VisibilityGroupRow>>.Succeeded([.. found ?? []])
            : rows.Caused(DataStoreVisibilityLog<VisibilityGroups>.GroupsNotRead(_logger, rows.NoValueReason().Message)).PassUp<IReadOnlyList<VisibilityGroupRow>>();
    }
}
