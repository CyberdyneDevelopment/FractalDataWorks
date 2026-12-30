using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using Fdw.Operations.Evaluations;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>
/// Lists the evaluations attached to a subject (FDW-3948), enabled or not, each with its last judgment on that subject (FDW-9546): read from the operational store, one
/// per evaluation, of the tenants the caller reaches.
/// </summary>
public abstract class GetSubjectEvaluationsEndpointBase : Endpoint<SubjectEvaluationsRequest, SubjectEvaluationResponse[]>
{
    private readonly IEvaluationLinks _links;
    private readonly IEvaluationLastJudgments _judgments;
    private readonly ILogger<GetSubjectEvaluationsEndpointBase> _logger;

    /// <summary>Initializes a new instance of the <see cref="GetSubjectEvaluationsEndpointBase"/> class.</summary>
    /// <param name="links">The evaluation links.</param>
    /// <param name="judgments">The last judgment of each evaluation on a subject (FDW-9546).</param>
    /// <param name="logger">The logger.</param>
    protected GetSubjectEvaluationsEndpointBase(IEvaluationLinks links, IEvaluationLastJudgments judgments, ILogger<GetSubjectEvaluationsEndpointBase>? logger)
    {
        _links = links;
        _judgments = judgments;
        _logger = logger ?? NullLogger<GetSubjectEvaluationsEndpointBase>.Instance;
    }

    /// <summary>Gets the policy the route requires: any type's read permission; the list then keeps the evaluations of the types the caller may read.</summary>
    protected virtual string ReadPolicy => EvaluationPermissions.AnyOf(EvaluationTypes.All().Values, EvaluationPermissions.Read);

    /// <inheritdoc />
    public override void Configure()
    {
        Get("/subjects/{Kind}/{SubjectId}/evaluations");
        Policies(ReadPolicy);
        Description(x => x.WithTags("evaluations"));
        Summary(s => s.Summary = "List the evaluations attached to a subject, each with its last judgment there");
        ConfigureEndpoint();
    }

    /// <summary>Override to add tags or additional endpoint configuration.</summary>
    protected virtual void ConfigureEndpoint()
    {
    }

    /// <inheritdoc />
    public override async Task HandleAsync(SubjectEvaluationsRequest req, CancellationToken ct)
    {
        EvaluationEndpointLog<GetSubjectEvaluationsEndpointBase>.ReadingSubject(_logger, req.Kind, req.SubjectId.ToString("D"));
        var result = await _links.EvaluationsOf(req.Kind, req.SubjectId, ct).ConfigureAwait(false);
        if (!result.HasSucceeded(out var resultValue) || resultValue is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
            return;
        }

        var judged = await _judgments.Of(req.Kind, req.SubjectId, ct).ConfigureAwait(false);
        if (!judged.HasSucceeded(out var judgedValue) || judgedValue is not { } last)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(judged, HttpContext)).ConfigureAwait(false);
            return;
        }

        var readable = await EvaluationAccess.TypesHeld(HttpContext, EvaluationTypes.All().Values, EvaluationPermissions.Read, _logger).ConfigureAwait(false);
        await Send.OkAsync(
            [.. resultValue.Where(evaluation => readable.Contains(evaluation.Implementation)).Select(evaluation => EvaluationMapper.ToSubjectEvaluation(evaluation, last))],
            ct).ConfigureAwait(false);
    }
}
