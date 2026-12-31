using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Operations.Policies;

/// <summary>
/// The holds and pauses policies keep open (FDW-9493), in ops.PolicyHold on the operational store, through the data gateway. The operational store has no row-level
/// security, so the reads and the release a route makes keep to the caller's reach, as the escalation alerts do; the gate's read of one subject is made under that
/// subject's own tenant.
/// </summary>
internal sealed class PolicyHoldStore : IPolicyHolds
{
    private const string PathName = "ops";
    private const string ContainerName = "PolicyHold";
    private static readonly string[] ReleaseSets = [nameof(PolicyHoldRow.ReleasedBy), nameof(PolicyHoldRow.ReleasedAt)];

    private readonly IDataGatewayProvider _dataGateways;
    private readonly string? _dataStoreName;
    private readonly IExecutionTenantScopes _scopes;
    private readonly IAuthenticationContextAccessor _authContext;
    private readonly ILogger<PolicyHoldStore> _logger;

    public PolicyHoldStore(
        IDataGatewayProvider dataGateways, string? dataStoreName, IExecutionTenantScopes scopes, IAuthenticationContextAccessor authContext, ILogger<PolicyHoldStore>? logger = null)
    {
        _dataGateways = dataGateways;
        _dataStoreName = dataStoreName;
        _scopes = scopes;
        _authContext = authContext;
        _logger = logger ?? NullLogger<PolicyHoldStore>.Instance;
    }

    // Resolved at the call, not held: the gateway is scoped and this store may outlive the scope it was made in.
    private IDataGateway Gateway => _dataGateways.ByName(DataGatewayNames.HostServices);

    private bool StoreIsStated => !string.IsNullOrWhiteSpace(_dataStoreName);

    private DataStoreTarget Target => new(_dataStoreName!, PathName, ContainerName);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<PolicyHold>> Open(PolicyHoldRequest request, CancellationToken cancellationToken = default)
    {
        if (!StoreIsStated)
        {
            return Failure.From(PolicyLog<PolicyHoldStore>.HoldStoreNotStated(_logger));
        }

        var open = await Active(request.TenantId, request.SubjectKind, request.SubjectId, request.HeldFrom, cancellationToken).ConfigureAwait(false);
        if (!open.HasSucceeded(out var openValue) || openValue is null)
        {
            return open.PassUp<PolicyHold>();
        }

        // A policy that fires again while its hold is open keeps the hold it opened: one hold per policy and subject.
        if (openValue.FirstOrDefault(hold => hold.PolicyId == request.PolicyId) is { } kept)
        {
            PolicyLog<PolicyHoldStore>.HoldAlreadyOpen(_logger, request.PolicyId, request.SubjectKind, request.SubjectId);
            return Result<PolicyHold>.Succeeded(kept);
        }

        var row = new PolicyHoldRow
        {
            Id = Guid.CreateVersion7(),
            TenantId = request.TenantId,
            PolicyId = request.PolicyId,
            SubjectKind = request.SubjectKind,
            SubjectId = request.SubjectId,
            EvaluationName = request.EvaluationName,
            HeldFrom = request.HeldFrom,
            HeldUntil = request.HeldUntil,
            OpenedBy = request.OpenedBy,
        };
        var inserted = await Gateway.Execute<int>(new InsertCommand<PolicyHoldRow>(row), Target, cancellationToken).ConfigureAwait(false);
        if (inserted.IsCancelled)
        {
            return inserted.PassUp<PolicyHold>();
        }

        if (inserted.IsFailure)
        {
            return inserted.Caused(PolicyLog<PolicyHoldStore>.HoldNotKept(_logger, row.Id, inserted.CurrentMessage)).PassUp<PolicyHold>();
        }

        PolicyLog<PolicyHoldStore>.HoldOpened(_logger, row.Id, row.PolicyId, row.SubjectKind, row.SubjectId, row.HeldUntil);
        return Result<PolicyHold>.Succeeded(Of(row));
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<PolicyHold>>> Active(Guid tenantId, string subjectKind, Guid subjectId, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        var read = await Read(new QueryCommand<PolicyHoldRow> { Filter = Equal(nameof(PolicyHoldRow.SubjectId), subjectId) }, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is null)
        {
            return read.PassUp<IReadOnlyList<PolicyHold>>();
        }

        return Result<IReadOnlyList<PolicyHold>>.Succeeded(
            [.. readValue
                .Where(row => row.TenantId == tenantId && string.Equals(row.SubjectKind, subjectKind, StringComparison.Ordinal) && IsActive(row, at))
                .Select(Of)]);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<PolicyHold>>> Active(DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        var read = await Read(new QueryCommand<PolicyHoldRow> { Filter = IsNull(nameof(PolicyHoldRow.ReleasedAt)) }, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is null)
        {
            return read.PassUp<IReadOnlyList<PolicyHold>>();
        }

        var reach = await _scopes.ToReachRows(_authContext.Current, cancellationToken).ConfigureAwait(false);
        if (!reach.HasSucceeded(out var reachValue) || reachValue is not { } scope)
        {
            return reach.PassUp<IReadOnlyList<PolicyHold>>();
        }

        return Result<IReadOnlyList<PolicyHold>>.Succeeded(
            [.. readValue.Where(row => scope.Reaches(row.TenantId) && IsActive(row, at)).OrderBy(row => row.HeldFrom).Select(Of)]);
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<int>> Release(Guid policyId, string releasedBy, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        var read = await Read(new QueryCommand<PolicyHoldRow> { Filter = Equal(nameof(PolicyHoldRow.PolicyId), policyId) }, cancellationToken).ConfigureAwait(false);
        if (!read.HasSucceeded(out var readValue) || readValue is null)
        {
            return read.PassUp<int>();
        }

        var reach = await _scopes.ToReachRows(_authContext.Current, cancellationToken).ConfigureAwait(false);
        if (!reach.HasSucceeded(out var reachValue) || reachValue is not { } scope)
        {
            return reach.PassUp<int>();
        }

        var released = 0;
        foreach (var row in readValue.Where(row => scope.Reaches(row.TenantId) && IsActive(row, at)))
        {
            row.ReleasedBy = releasedBy;
            row.ReleasedAt = at;
            var updated = await Gateway.Execute<int>(
                new UpdateCommand<PolicyHoldRow>(row) { Filter = Equal(nameof(PolicyHoldRow.Id), row.Id), Sets = ReleaseSets }, Target, cancellationToken).ConfigureAwait(false);
            if (updated.IsCancelled)
            {
                return updated.PassUp<int>();
            }

            if (updated.IsFailure)
            {
                return updated.Caused(PolicyLog<PolicyHoldStore>.HoldNotKept(_logger, row.Id, updated.CurrentMessage)).PassUp<int>();
            }

            released++;
        }

        PolicyLog<PolicyHoldStore>.HoldsReleased(_logger, policyId, released, releasedBy);
        return Result<int>.Succeeded(released);
    }

    private static bool IsActive(PolicyHoldRow row, DateTimeOffset at)
        => row.ReleasedAt is null && row.HeldFrom <= at && (row.HeldUntil is not { } until || until > at);

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<PolicyHoldRow>>> Read(QueryCommand<PolicyHoldRow> command, CancellationToken cancellationToken)
    {
        if (!StoreIsStated)
        {
            return Failure.From(PolicyLog<PolicyHoldStore>.HoldStoreNotStated(_logger));
        }

        var result = await Gateway.Execute<IEnumerable<PolicyHoldRow>>(command, Target, cancellationToken).ConfigureAwait(false);
        if (result.IsCancelled)
        {
            return result.PassUp<IReadOnlyList<PolicyHoldRow>>();
        }

        if (!result.HasSucceeded(out var resultValue) || resultValue is null)
        {
            return result.Caused(PolicyLog<PolicyHoldStore>.HoldsNotRead(_logger, result.CurrentMessage)).PassUp<IReadOnlyList<PolicyHoldRow>>();
        }

        return Result<IReadOnlyList<PolicyHoldRow>>.Succeeded([.. resultValue]);
    }

    private static PolicyHold Of(PolicyHoldRow row) => new(
        row.Id, row.TenantId, row.PolicyId, row.SubjectKind, row.SubjectId, row.EvaluationName, row.HeldFrom, row.HeldUntil, row.ReleasedBy, row.ReleasedAt, row.OpenedBy);

    private static FilterExpression Equal(string property, object value) => new()
    {
        Root = new FilterCondition { PropertyName = property, Operator = FilterOperators.ByName("Equal"), Value = value }
    };

    private static FilterExpression IsNull(string property) => new()
    {
        Root = new FilterCondition { PropertyName = property, Operator = FilterOperators.ByName("IsNull") }
    };
}
