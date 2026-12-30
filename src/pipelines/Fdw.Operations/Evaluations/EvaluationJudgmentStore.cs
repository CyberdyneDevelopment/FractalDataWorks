using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Data;
using Fdw.Data.Abstractions;
using Fdw.Operations.Execution;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Operations.Evaluations;

/// <summary>
/// The last judgment of each evaluation on each subject (FDW-9499), in ops.EvaluationJudgment on the operational store, through the data gateway: one row per tenant,
/// evaluation, subject kind and subject, inserted at the first judgment and updated at every one after.
/// </summary>
internal sealed class EvaluationJudgmentStore : IEvaluationJudgments, IEvaluationLastJudgments
{
    private const string PathName = "ops";
    private const string ContainerName = "EvaluationJudgment";
    private const string What = "judgments";
    private static readonly string[] JudgedSets =
        [nameof(EvaluationJudgmentRow.JudgedAt), nameof(EvaluationJudgmentRow.Outcome), nameof(EvaluationJudgmentRow.NotJudgedReason)];
    private static readonly string[] FiredSets =
        [.. JudgedSets, nameof(EvaluationJudgmentRow.LastFiredAt), nameof(EvaluationJudgmentRow.LastFiredPolicyId), nameof(EvaluationJudgmentRow.LastFiredPolicyName)];

    private readonly IDataGatewayProvider _dataGateways;
    private readonly string? _dataStoreName;
    private readonly IExecutionTenantScopes _scopes;
    private readonly IAuthenticationContextAccessor _authContext;
    private readonly ILogger<EvaluationJudgmentStore> _logger;

    /// <summary>Initializes a new instance of the <see cref="EvaluationJudgmentStore"/> class.</summary>
    /// <param name="dataGateways">Supplies the gateway onto the operational store.</param>
    /// <param name="dataStoreName">The operational store, as the host states it.</param>
    /// <param name="scopes">The tenants a caller reaches, which a read keeps to: the operational store has no row security (FDW-9546).</param>
    /// <param name="authContext">The caller.</param>
    /// <param name="logger">The logger.</param>
    public EvaluationJudgmentStore(
        IDataGatewayProvider dataGateways, string? dataStoreName, IExecutionTenantScopes scopes, IAuthenticationContextAccessor authContext, ILogger<EvaluationJudgmentStore>? logger = null)
    {
        _dataGateways = dataGateways;
        _dataStoreName = dataStoreName;
        _scopes = scopes;
        _authContext = authContext;
        _logger = logger ?? NullLogger<EvaluationJudgmentStore>.Instance;
    }

    // Resolved at the call, not held: the gateway is scoped and this store may outlive the scope it was made in.
    private IDataGateway Gateway => _dataGateways.ByName(DataGatewayNames.HostServices);

    private DataStoreTarget Target => new(_dataStoreName!, PathName, ContainerName);

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result> Keep(EvaluationJudgment judgment, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_dataStoreName))
        {
            return Failure.From(EvaluationLog<EvaluationJudgmentStore>.EvaluationStoreNotStated(_logger, What));
        }

        var read = await Gateway.Execute<IEnumerable<EvaluationJudgmentRow>>(
            new QueryCommand<EvaluationJudgmentRow> { Filter = Equal(nameof(EvaluationJudgmentRow.EvaluationId), judgment.EvaluationId) }, Target, cancellationToken)
            .ConfigureAwait(false);
        if (read.IsCancelled)
        {
            return read.WithoutValue();
        }

        if (!read.HasSucceeded(out var rows) || rows is null)
        {
            return read.Caused(EvaluationLog<EvaluationJudgmentStore>.EvaluationStoreNotRead(_logger, What, read.CurrentMessage)).PassUp();
        }

        var kept = rows.FirstOrDefault(row => row.TenantId == judgment.TenantId && row.SubjectId == judgment.SubjectId
            && string.Equals(row.SubjectKind, judgment.SubjectKind, StringComparison.Ordinal));
        var written = kept is null
            ? await Gateway.Execute<int>(new InsertCommand<EvaluationJudgmentRow>(Stated(new EvaluationJudgmentRow { Id = Guid.CreateVersion7() }, judgment)), Target, cancellationToken)
                .ConfigureAwait(false)
            : await Gateway.Execute<int>(
                new UpdateCommand<EvaluationJudgmentRow>(Stated(kept, judgment))
                {
                    Filter = Equal(nameof(EvaluationJudgmentRow.Id), kept.Id),
                    Sets = judgment.Fired is null ? JudgedSets : FiredSets,
                }, Target, cancellationToken).ConfigureAwait(false);
        if (written.IsCancelled)
        {
            return written.WithoutValue();
        }

        if (written.IsFailure)
        {
            return written.Caused(EvaluationLog<EvaluationJudgmentStore>.JudgmentNotKept(_logger, judgment.EvaluationId, judgment.SubjectKind, judgment.SubjectId, written.CurrentMessage)).PassUp();
        }

        EvaluationLog<EvaluationJudgmentStore>.JudgmentKept(_logger, judgment.EvaluationId, judgment.SubjectKind, judgment.SubjectId, judgment.Outcome.Name);
        return Result.Succeeded();
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public async Task<Result<IReadOnlyList<EvaluationLastJudgment>>> Of(string subjectKind, Guid subjectId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_dataStoreName))
        {
            return Failure.From(EvaluationLog<EvaluationJudgmentStore>.EvaluationStoreNotStated(_logger, What));
        }

        var read = await Gateway.Execute<IEnumerable<EvaluationJudgmentRow>>(
            new QueryCommand<EvaluationJudgmentRow> { Filter = Equal(nameof(EvaluationJudgmentRow.SubjectId), subjectId) }, Target, cancellationToken).ConfigureAwait(false);
        if (read.IsCancelled)
        {
            return read.PassUp<IReadOnlyList<EvaluationLastJudgment>>();
        }

        if (!read.HasSucceeded(out var rows) || rows is null)
        {
            return read.Caused(EvaluationLog<EvaluationJudgmentStore>.EvaluationStoreNotRead(_logger, What, read.CurrentMessage)).PassUp<IReadOnlyList<EvaluationLastJudgment>>();
        }

        // Why the tenants are kept to here: the operational store has no row security, so the rows of a tenant the caller does not reach are left out by the store itself.
        var reach = await _scopes.ToReachRows(_authContext.Current, cancellationToken).ConfigureAwait(false);
        if (!reach.HasSucceeded(out var reachValue) || reachValue is not { } scope)
        {
            return reach.PassUp<IReadOnlyList<EvaluationLastJudgment>>();
        }

        IReadOnlyList<EvaluationLastJudgment> last =
        [
            .. rows
                .Where(row => string.Equals(row.SubjectKind, subjectKind, StringComparison.Ordinal) && scope.Reaches(row.TenantId))
                .Select(row => new EvaluationLastJudgment(
                    row.EvaluationId, row.JudgedAt, row.Outcome, row.NotJudgedReason, row.LastFiredAt, row.LastFiredPolicyId, row.LastFiredPolicyName)),
        ];
        EvaluationLog<EvaluationJudgmentStore>.JudgmentsRead(_logger, subjectKind, subjectId, last.Count);
        return Result<IReadOnlyList<EvaluationLastJudgment>>.Succeeded(last);
    }

    // The row as the judgment states it. The last fire is written only when a rule fired; the update leaves the stored one otherwise.
    private static EvaluationJudgmentRow Stated(EvaluationJudgmentRow row, EvaluationJudgment judgment)
    {
        row.TenantId = judgment.TenantId;
        row.EvaluationId = judgment.EvaluationId;
        row.SubjectKind = judgment.SubjectKind;
        row.SubjectId = judgment.SubjectId;
        row.JudgedAt = judgment.JudgedAt;
        row.Outcome = judgment.Outcome.Name;
        row.NotJudgedReason = judgment.NotJudged?.Name;
        if (judgment.Fired is { } fired)
        {
            row.LastFiredAt = judgment.JudgedAt;
            row.LastFiredPolicyId = fired.PolicyId;
            row.LastFiredPolicyName = fired.PolicyName;
        }

        return row;
    }

    private static FilterExpression Equal(string property, object value) => new()
    {
        Root = new FilterCondition { PropertyName = property, Operator = FilterOperators.ByName("Equal"), Value = value }
    };
}
