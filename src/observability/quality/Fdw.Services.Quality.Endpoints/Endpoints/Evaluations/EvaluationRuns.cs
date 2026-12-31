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
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="user">The caller.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The tenant; a failure when the caller has none.</returns>
    [ReturnsResultCodes(20002)]
    public static Result<Guid> CallerTenant<TOwner>(ClaimsPrincipal user, ILogger<TOwner> logger)
    {
        return new ClaimsPrincipalAuthenticationContext(user).ActiveTenantId is { } tenant && tenant != Guid.Empty
            ? Result<Guid>.Succeeded(tenant)
            : Failure.From(QualityCheckEndpointLog<TOwner>.NoActiveTenant(logger));
    }

    /// <summary>
    /// Checks a read of a data set against evaluations of it, keeps each verdict, then judges the rules the evaluations state so their policies fire (FDW-9497).
    /// </summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="checks">The checks of data sets.</param>
    /// <param name="gateway">The gateway the verdicts are written through.</param>
    /// <param name="operationalStore">The data store that holds the executions.</param>
    /// <param name="subject">The read.</param>
    /// <param name="enabled">The checks to run.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>One answer per check; a failure when an evaluator cannot be built, a verdict cannot be kept, or the rules cannot be judged.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<IReadOnlyList<EvaluationRunResultResponse>>> CheckAndRecord<TOwner>(
        IQualityChecks checks,
        IDataGateway gateway,
        string? operationalStore,
        DataSetRead subject,
        IReadOnlyList<QualityCheckTarget> enabled,
        ILogger<TOwner> logger,
        CancellationToken cancellationToken = default)
    {
        var checkedSubject = await checks.Check(subject, enabled, cancellationToken).ConfigureAwait(false);
        if (!checkedSubject.HasSucceeded(out var checkedValue) || checkedValue is not { } done)
        {
            return checkedSubject.PassUp<IReadOnlyList<EvaluationRunResultResponse>>();
        }

        // Why a verdict that cannot be kept is the answer and not a 200 (FDW-1363): a check nobody can read back again is the unrecorded "it passed" this
        // feature exists to end.
        var answers = new List<EvaluationRunResultResponse>();
        foreach (var check in done)
        {
            var record = Of(check, subject);
            var kept = await Record(gateway, operationalStore, record, logger, cancellationToken).ConfigureAwait(false);
            if (!kept.IsSuccess)
            {
                return kept.PassUp<IReadOnlyList<EvaluationRunResultResponse>>();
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
        return fired.IsSuccess
            ? Result<IReadOnlyList<EvaluationRunResultResponse>>.Succeeded(answers)
            : fired.PassUp<IReadOnlyList<EvaluationRunResultResponse>>();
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
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="gateway">The gateway.</param>
    /// <param name="operationalStore">The data store that holds the executions.</param>
    /// <param name="record">The row.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The result.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result> Record<TOwner>(
        IDataGateway gateway,
        string? operationalStore,
        EvaluationRunRecord record,
        ILogger<TOwner> logger,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(operationalStore))
            return Failure.From(QualityCheckEndpointLog<TOwner>.ExecutionStoreNotNamed(logger));

        var written = await gateway.Execute<int>(
            Insert.Into<EvaluationRunRecord>(ContainerName).DataStore(operationalStore).Path(PathName).Value(record),
            cancellationToken).ConfigureAwait(false);
        if (written.IsCancelled) return written.WithoutValue();
        if (!written.IsSuccess)
            return written.Caused(QualityCheckEndpointLog<TOwner>.ExecutionNotRecorded(logger, record.EvaluationId, written.CurrentMessage)).PassUp();

        QualityCheckEndpointLog<TOwner>.ExecutionRecorded(logger, record.EvaluationId, record.DataSetName, record.Outcome);
        return Result.Succeeded();
    }

    /// <summary>The newest recorded runs of one evaluation.</summary>
    /// <typeparam name="TOwner">The class whose logger is passed.</typeparam>
    /// <param name="gateway">The gateway.</param>
    /// <param name="operationalStore">The data store that holds the executions.</param>
    /// <param name="tenantId">The caller's tenant.</param>
    /// <param name="evaluationId">The evaluation.</param>
    /// <param name="dataSetName">The data set whose runs are read; none reads those of every data set.</param>
    /// <param name="take">How many to read.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The rows, newest first.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public static async Task<Result<IReadOnlyList<EvaluationRunRecord>>> ForEvaluation<TOwner>(
        IDataGateway gateway,
        string? operationalStore,
        Guid tenantId,
        Guid evaluationId,
        string? dataSetName,
        int take,
        ILogger<TOwner> logger,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(operationalStore))
            return Failure.From(QualityCheckEndpointLog<TOwner>.ExecutionStoreNotNamed(logger));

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
        if (read.IsCancelled) return read.PassUp<IReadOnlyList<EvaluationRunRecord>>();
        if (!read.HasSucceeded(out var readValue) || readValue is not { } rows)
        {
            return read.Caused(
                QualityCheckEndpointLog<TOwner>.ExecutionsNotRead(logger, evaluationId.ToString("D"), read.CurrentMessage)).PassUp<IReadOnlyList<EvaluationRunRecord>>();
        }

        return Result<IReadOnlyList<EvaluationRunRecord>>.Succeeded([.. rows]);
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
