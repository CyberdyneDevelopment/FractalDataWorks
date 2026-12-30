namespace Fdw.Operations.Clients;

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Clients.Models;
using Fdw.Results;
using Fdw.Web.Clients.Abstractions;
using Microsoft.Extensions.Logging;

/// <summary>
/// API client for the evaluation routes (FDW-9867; it replaces the quality client): create, read, replace and delete an evaluation, attach it, run it on the data
/// sets it is on, and read its recorded runs and how they stand.
/// </summary>
public class EvaluationApiClient : ApiClientBase
{
    /// <summary>Initializes a new instance of the <see cref="EvaluationApiClient"/> class.</summary>
    /// <param name="httpClient">The HTTP client.</param>
    /// <param name="logger">The logger.</param>
    public EvaluationApiClient(HttpClient httpClient, ILogger<EvaluationApiClient> logger)
        : base(httpClient, logger)
    {
    }

    /// <summary>Lists the evaluations.</summary>
    /// <param name="types">The types to keep; none keeps every evaluation.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A result containing the evaluations.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyList<EvaluationListItemPayload>>> GetEvaluations(IReadOnlyList<string> types, CancellationToken ct = default)
        => GetList<EvaluationListItemPayload>(
            types.Count == 0 ? "evaluations" : "evaluations?" + string.Join('&', types.Select(type => "type=" + Uri.EscapeDataString(type))), ct);

    /// <summary>Gets an evaluation with its configuration and rules.</summary>
    /// <param name="name">Its name.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A result containing the evaluation.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<EvaluationDetailPayload>> GetEvaluation(string name, CancellationToken ct = default)
        => Get<EvaluationDetailPayload>($"evaluations/{Uri.EscapeDataString(name)}", ct);

    /// <summary>Creates an evaluation; it is attached to a subject separately.</summary>
    /// <param name="evaluation">The evaluation.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A result containing the created evaluation.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<EvaluationDetailPayload>> CreateEvaluation(EvaluationDetailPayload evaluation, CancellationToken ct = default)
        => Post<EvaluationDetailPayload, EvaluationDetailPayload>("evaluations", evaluation, ct);

    /// <summary>Replaces an evaluation with the given one, of the same name and type.</summary>
    /// <param name="evaluation">The evaluation, whole.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A result containing the stored evaluation.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<EvaluationDetailPayload>> ReplaceEvaluation(EvaluationDetailPayload evaluation, CancellationToken ct = default)
        => Patch<EvaluationDetailPayload, EvaluationDetailPayload>($"evaluations/{Uri.EscapeDataString(evaluation.Name)}", evaluation, ct);

    /// <summary>Deletes an evaluation.</summary>
    /// <param name="name">Its name.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A result indicating whether the deletion succeeded.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> DeleteEvaluation(string name, CancellationToken ct = default)
        => Delete($"evaluations/{Uri.EscapeDataString(name)}", ct);

    /// <summary>Attaches an evaluation to a subject.</summary>
    /// <param name="name">The evaluation's name.</param>
    /// <param name="kind">The subject's kind.</param>
    /// <param name="subjectId">The subject.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A result indicating whether it was attached.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Attach(string name, string kind, Guid subjectId, CancellationToken ct = default)
        => Post($"evaluations/{Uri.EscapeDataString(name)}/subjects/{Uri.EscapeDataString(kind)}/{subjectId}", ct);

    /// <summary>Detaches an evaluation from a subject.</summary>
    /// <param name="name">The evaluation's name.</param>
    /// <param name="kind">The subject's kind.</param>
    /// <param name="subjectId">The subject.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A result indicating whether it was detached.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result> Detach(string name, string kind, Guid subjectId, CancellationToken ct = default)
        => Delete($"evaluations/{Uri.EscapeDataString(name)}/subjects/{Uri.EscapeDataString(kind)}/{subjectId}", ct);

    /// <summary>Lists what an evaluation is attached to.</summary>
    /// <param name="name">The evaluation's name.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A result containing the subjects.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyList<EvaluationSubjectPayload>>> GetSubjects(string name, CancellationToken ct = default)
        => GetList<EvaluationSubjectPayload>($"evaluations/{Uri.EscapeDataString(name)}/subjects", ct);

    /// <summary>Runs an evaluation on each data set it is attached to.</summary>
    /// <param name="id">The evaluation.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A result containing what each run answered.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyList<EvaluationRunResultPayload>>> Run(Guid id, CancellationToken ct = default)
        => PostWithResponse<IReadOnlyList<EvaluationRunResultPayload>>($"evaluations/{id}/run", ct);

    /// <summary>Runs the evaluations of a data set.</summary>
    /// <param name="dataSetId">The data set.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A result containing what each run answered.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyList<EvaluationRunResultPayload>>> RunDataSet(Guid dataSetId, CancellationToken ct = default)
        => PostWithResponse<IReadOnlyList<EvaluationRunResultPayload>>($"subjects/DataSet/{dataSetId}/evaluations/run", ct);

    /// <summary>Reads the newest recorded runs of an evaluation.</summary>
    /// <param name="id">The evaluation.</param>
    /// <param name="take">How many.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A result containing the runs.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyList<EvaluationRunPayload>>> GetRuns(Guid id, int take, CancellationToken ct = default)
        => Get<IReadOnlyList<EvaluationRunPayload>>($"evaluations/{id}/runs?take={take}", ct);

    /// <summary>Reads the latest recorded run of each of a data set's evaluations.</summary>
    /// <param name="dataSetId">The data set.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A result containing the runs.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<IReadOnlyList<EvaluationRunPayload>>> GetLatestRuns(Guid dataSetId, CancellationToken ct = default)
        => Get<IReadOnlyList<EvaluationRunPayload>>($"subjects/DataSet/{dataSetId}/evaluations/runs/latest", ct);

    /// <summary>Reads how the checks of data sets stand.</summary>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>A result containing the counts.</returns>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public Task<Result<EvaluationRunCountsPayload>> GetRunCounts(CancellationToken ct = default)
        => Get<EvaluationRunCountsPayload>("evaluations/run-counts", ct);
}
