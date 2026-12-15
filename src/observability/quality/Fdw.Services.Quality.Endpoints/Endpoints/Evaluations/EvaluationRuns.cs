using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Commands.Data;
using Fdw.Commands.Data.Extensions;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Results;
using Fdw.Services.Authentication.Abstractions.Security;
using Fdw.Services.Data.Abstractions;
using Fdw.Services.Quality.Checks;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Quality.Endpoints;

/// <summary>
/// The recorded runs of evaluations on data sets, the rows of <c>dq.QualityRuleExecution</c> (FDW-1363), keyed by the evaluation's id and type (FDW-9497).
/// </summary>
public static class EvaluationRuns
{
    /// <summary>The path of the executions container.</summary>
    public const string PathName = "dq";

    /// <summary>The executions container.</summary>
    public const string ContainerName = "QualityRuleExecution";

    /// <summary>The caller's active tenant, which a verdict is kept under.</summary>
    /// <param name="user">The caller.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The tenant; a failure when the caller has none.</returns>
    public static IGenericResult<Guid> CallerTenant(ClaimsPrincipal user, ILogger logger)
    {
        return new ClaimsPrincipalAuthenticationContext(user).ActiveTenantId is { } tenant && tenant != Guid.Empty
            ? GenericResult<Guid>.Success(tenant)
            : GenericResult<Guid>.Failure(QualityCheckEndpointLog.NoActiveTenant(logger));
    }

    /// <summary>
    /// Checks a read of a data set against evaluations of it, keeps each verdict, then judges the rules the evaluations state so their policies fire (FDW-9497).
    /// </summary>
    /// <param name="checks">The checks of data sets.</param>
    /// <param name="gateway">The gateway the verdicts are written through.</param>
    /// <param name="operationalStore">The data store that holds the executions.</param>
    /// <param name="subject">The read.</param>
    /// <param name="enabled">The checks to run.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>One answer per check; a failure when an evaluator cannot be built, a verdict cannot be kept, or the rules cannot be judged.</returns>
    public static async Task<IGenericResult<IReadOnlyList<EvaluationRunResultResponse>>> CheckAndRecord(
        IQualityChecks checks,
        IDataGateway gateway,
        string? operationalStore,
        DataSetRead subject,
        IReadOnlyList<QualityCheckTarget> enabled,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        var checkedSubject = await checks.Check(subject, enabled, cancellationToken).ConfigureAwait(false);
        if (checkedSubject.IsFailure || checkedSubject.Value is not { } done)
        {
            return checkedSubject.ToNewResult<IReadOnlyList<EvaluationRunResultResponse>>();
        }

        // Why a verdict that cannot be kept is the answer and not a 200 (FDW-1363): a check nobody can read back again is the unrecorded "it passed" this
        // feature exists to end.
        var answers = new List<EvaluationRunResultResponse>();
        foreach (var check in done)
        {
            var record = Of(check, subject);
            var kept = await Record(gateway, operationalStore, record, logger, cancellationToken).ConfigureAwait(false);
            if (kept.IsFailure)
            {
                return kept.ToNewResult<IReadOnlyList<EvaluationRunResultResponse>>();
            }

            answers.Add(new EvaluationRunResultResponse
            {
                EvaluationId = record.EvaluationId,
                DataSetName = record.DataSetName,
                RunId = record.Id,
                Status = record.Outcome,
                FailureCount = record.FailCount,
                TotalCount = subject.Rows.Count,
                ExecutedAt = subject.At.UtcDateTime,
                ErrorMessage = record.ErrorMessage,
            });
        }

        var fired = await checks.Fire(subject, done, cancellationToken).ConfigureAwait(false);
        return fired.IsFailure
            ? fired.ToNewResult<IReadOnlyList<EvaluationRunResultResponse>>()
            : GenericResult<IReadOnlyList<EvaluationRunResultResponse>>.Success(answers);
    }

    /// <summary>The row that keeps one check's verdict.</summary>
    /// <param name="check">The check.</param>
    /// <param name="subject">The read it was checked against.</param>
    /// <returns>The row.</returns>
    public static EvaluationRunRecord Of(QualityCheck check, DataSetRead subject)
    {
        var measurement = check.Verdict.Measurement;
        return new EvaluationRunRecord
        {
            Id = Guid.CreateVersion7(),
            TenantId = subject.TenantId,
            EvaluationId = check.Target.Configuration.Id,
            DataSetName = subject.Name,
            FieldName = check.Target.Configuration.FieldName,
            EvaluationType = check.Target.Type.Name,
            Severity = check.Target.Configuration.Severity,
            Outcome = check.Verdict.Outcome.Name,
            ExecutedAt = subject.At,
            PassCount = check.Verdict.PassCount,
            FailCount = check.Verdict.FailCount,
            SkipCount = check.Verdict.SkipCount,
            ExecutionDurationMs = check.DurationMs,
            ErrorMessage = measurement.NotJudged is { } reason ? $"{reason.Name}: {measurement.Detail}" : null,
            CreatedAt = DateTimeOffset.UtcNow,
        };
    }

    /// <summary>Keeps one verdict.</summary>
    /// <param name="gateway">The gateway.</param>
    /// <param name="operationalStore">The data store that holds the executions.</param>
    /// <param name="record">The row.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    public static async Task<IGenericResult> Record(
        IDataGateway gateway,
        string? operationalStore,
        EvaluationRunRecord record,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(operationalStore))
            return GenericResult.Failure(QualityCheckEndpointLog.ExecutionStoreNotNamed(logger));

        var written = await gateway.Execute<int>(
            Insert.Into<EvaluationRunRecord>(ContainerName).DataStore(operationalStore).Path(PathName).Value(record),
            cancellationToken).ConfigureAwait(false);
        if (written.IsFailure)
            return GenericResult.Failure(QualityCheckEndpointLog.ExecutionNotRecorded(logger, record.EvaluationId, written.CurrentMessage));

        QualityCheckEndpointLog.ExecutionRecorded(logger, record.EvaluationId, record.DataSetName, record.Outcome);
        return GenericResult.Success();
    }

    /// <summary>The newest recorded runs of one evaluation.</summary>
    /// <param name="gateway">The gateway.</param>
    /// <param name="operationalStore">The data store that holds the executions.</param>
    /// <param name="tenantId">The caller's tenant.</param>
    /// <param name="evaluationId">The evaluation.</param>
    /// <param name="dataSetName">The data set whose runs are read; none reads those of every data set.</param>
    /// <param name="take">How many to read.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The rows, newest first.</returns>
    public static async Task<IGenericResult<IReadOnlyList<EvaluationRunRecord>>> ForEvaluation(
        IDataGateway gateway,
        string? operationalStore,
        Guid tenantId,
        Guid evaluationId,
        string? dataSetName,
        int take,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(operationalStore))
            return GenericResult<IReadOnlyList<EvaluationRunRecord>>.Failure(QualityCheckEndpointLog.ExecutionStoreNotNamed(logger));

        var query = Query.From<EvaluationRunRecord>(operationalStore, PathName, ContainerName)
            .Where("TenantId", tenantId)
            .Where("EvaluationId", evaluationId);
        // One data set's runs of an evaluation that is on several; none stated reads them all.
        var read = await gateway.Execute<IEnumerable<EvaluationRunRecord>>(
            (dataSetName is null ? query : query.Where("DataSetName", dataSetName))
                .OrderByDescending("ExecutedAt")
                .Paging(0, take)
                .Build(),
            cancellationToken).ConfigureAwait(false);
        return read.IsFailure || read.Value is not { } rows
            ? GenericResult<IReadOnlyList<EvaluationRunRecord>>.Failure(
                QualityCheckEndpointLog.ExecutionsNotRead(logger, evaluationId.ToString("D"), read.CurrentMessage))
            : GenericResult<IReadOnlyList<EvaluationRunRecord>>.Success([.. rows]);
    }

    /// <summary>The answer for a recorded check.</summary>
    /// <param name="record">The row.</param>
    /// <returns>The answer.</returns>
    public static EvaluationRunResponse ToResponse(EvaluationRunRecord record)
    {
        return new EvaluationRunResponse
        {
            Id = record.Id,
            EvaluationId = record.EvaluationId,
            DataSetName = record.DataSetName,
            FieldName = record.FieldName,
            EvaluationType = record.EvaluationType,
            Severity = record.Severity,
            Outcome = record.Outcome,
            ExecutedAt = record.ExecutedAt,
            PassCount = record.PassCount,
            FailCount = record.FailCount,
            SkipCount = record.SkipCount,
            ExecutionDurationMs = record.ExecutionDurationMs,
            ErrorMessage = record.ErrorMessage,
        };
    }
}
