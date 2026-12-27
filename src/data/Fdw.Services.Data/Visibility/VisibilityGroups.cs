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
    private readonly ILogger _logger;

    public VisibilityGroups(IConfigurationGatewayProvider gateways, string dataStoreName, ILogger logger)
    {
        _gateways = gateways;
        _dataStoreName = dataStoreName;
        _target = new DataStoreTarget(dataStoreName, PathName, ContainerName);
        _logger = logger;
    }

    /// <summary>The group that stands for exactly these organizations, made when none does; null for no organizations.</summary>
    public async Task<IGenericResult<Guid?>> Of(IReadOnlyCollection<Guid> organizationIds, CancellationToken cancellationToken)
    {
        var wanted = organizationIds.ToHashSet();
        if (wanted.Count == 0) return GenericResult<Guid?>.Success(null);

        var read = await Current(cancellationToken).ConfigureAwait(false);
        if (read.IsFailure) return read.ToNewResult<Guid?>();

        var existing = read.Value!
            .Where(row => string.Equals(row.GroupType, VisibilityGroupRow.OrgGroupType, StringComparison.Ordinal))
            .GroupBy(row => row.GroupId)
            .FirstOrDefault(group => group.All(row => row.OrgId is { } org && wanted.Contains(org)) && group.Select(row => row.OrgId).Distinct().Count() == wanted.Count);
        if (existing is not null) return GenericResult<Guid?>.Success(existing.Key);

        var groupId = Guid.CreateVersion7();
        var gateway = _gateways.Get(_dataStoreName);
        if (gateway.IsFailure) return GenericResult<Guid?>.Failure(DataStoreVisibilityLog.GroupNotMade(_logger, groupId, gateway.FailureReason().Message));

        var rows = wanted.Select(org => new VisibilityGroupRow { GroupId = groupId, OrgId = org }).ToList();
        var made = await gateway.Value!.Execute<int>(new InsertCommand<VisibilityGroupRow>(rows), _target, cancellationToken).ConfigureAwait(false);
        if (made.IsFailure) return GenericResult<Guid?>.Failure(DataStoreVisibilityLog.GroupNotMade(_logger, groupId, made.FailureReason().Message));

        DataStoreVisibilityLog.GroupMade(_logger, groupId, rows.Count);
        return GenericResult<Guid?>.Success(groupId);
    }

    /// <summary>The organizations a group stands for; none for no group.</summary>
    public async Task<IGenericResult<IReadOnlyList<Guid>>> OrganizationsOf(Guid? groupId, CancellationToken cancellationToken)
    {
        if (groupId is not { } id) return GenericResult<IReadOnlyList<Guid>>.Success([]);

        var read = await Current(cancellationToken).ConfigureAwait(false);
        if (read.IsFailure) return read.ToNewResult<IReadOnlyList<Guid>>();

        IReadOnlyList<Guid> organizations = [.. read.Value!.Where(row => row.GroupId == id && row.OrgId is not null).Select(row => row.OrgId!.Value).Distinct()];
        return GenericResult<IReadOnlyList<Guid>>.Success(organizations);
    }

    // Every current group row: the table holds one row per organization of each combination in use, so it is small.
    private async Task<IGenericResult<IReadOnlyList<VisibilityGroupRow>>> Current(CancellationToken cancellationToken)
    {
        var gateway = _gateways.Get(_dataStoreName);
        if (gateway.IsFailure) return GenericResult<IReadOnlyList<VisibilityGroupRow>>.Failure(DataStoreVisibilityLog.GroupsNotRead(_logger, gateway.FailureReason().Message));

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
        var rows = await gateway.Value!.Execute<IEnumerable<VisibilityGroupRow>>(command, _target, useCache: false, cancellationToken).ConfigureAwait(false);
        return rows.IsFailure
            ? GenericResult<IReadOnlyList<VisibilityGroupRow>>.Failure(DataStoreVisibilityLog.GroupsNotRead(_logger, rows.FailureReason().Message))
            : GenericResult<IReadOnlyList<VisibilityGroupRow>>.Success([.. rows.Value ?? []]);
    }
}
