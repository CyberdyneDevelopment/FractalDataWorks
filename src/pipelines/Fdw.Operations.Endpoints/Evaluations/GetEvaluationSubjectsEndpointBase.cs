using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Results;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>Base for GET /evaluations/{Name}/subjects (FDW-9867): what an evaluation is attached to.</summary>
public abstract class GetEvaluationSubjectsEndpointBase : Endpoint<EvaluationNameRequest, EvaluationSubjectResponse[]>
{
    private readonly IEvaluationConfigurationProvider _evaluations;
    private readonly IEvaluationLinks _links;
    private readonly ILogger<GetEvaluationSubjectsEndpointBase> _logger;

    /// <summary>Initializes a new instance of the <see cref="GetEvaluationSubjectsEndpointBase"/> class.</summary>
    /// <param name="evaluations">The evaluations.</param>
    /// <param name="links">What they are attached to.</param>
    /// <param name="logger">The logger.</param>
    protected GetEvaluationSubjectsEndpointBase(IEvaluationConfigurationProvider evaluations, IEvaluationLinks links, ILogger<GetEvaluationSubjectsEndpointBase>? logger)
    {
        _evaluations = evaluations;
        _links = links;
        _logger = logger ?? NullLogger<GetEvaluationSubjectsEndpointBase>.Instance;
    }

    /// <summary>Gets the policy the route requires: any type's read permission; the handler then holds the call to the permission of the evaluation's type.</summary>
    protected virtual string ReadPolicy => EvaluationPermissions.AnyOf(EvaluationTypes.All().Values, EvaluationPermissions.Read);

    /// <inheritdoc/>
    public override void Configure()
    {
        Get("/evaluations/{Name}/subjects");
        Policies(ReadPolicy);
        Description(x => x.WithTags("evaluations"));
        Summary(s => s.Summary = "List the subjects an evaluation is attached to");
        ConfigureEndpoint();
    }

    /// <summary>Lets a host add to the route.</summary>
    protected virtual void ConfigureEndpoint()
    {
    }

    /// <inheritdoc/>
    public override async Task HandleAsync(EvaluationNameRequest req, CancellationToken ct)
    {
        var result = await Subjects(req.Name, ct).ConfigureAwait(false);
        if (!result.HasSucceeded(out var resultValue) || resultValue is not { } subjects)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync([.. subjects], ct).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<IReadOnlyList<EvaluationSubjectResponse>>> Subjects(string name, CancellationToken ct)
    {
        var stored = await _evaluations.Get(name, ct).ConfigureAwait(false);
        if (!stored.HasSucceeded(out var storedValue))
        {
            return stored.PassUp<IReadOnlyList<EvaluationSubjectResponse>>();
        }

        if (storedValue is not { } evaluation)
        {
            return Failure.From(OperationsResultCodes.ByName("EvaluationNotFound"), _logger, ResultDetails.Create().With("Evaluation", name));
        }

        var allowed = await EvaluationAccess.Require(HttpContext, evaluation.Implementation, EvaluationPermissions.Read, _logger).ConfigureAwait(false);
        if (!allowed.IsSuccess)
        {
            return allowed.PassUp<IReadOnlyList<EvaluationSubjectResponse>>();
        }

        var subjects = new List<EvaluationSubjectResponse>();
        foreach (var kind in EvaluationSubjectKinds.All().Where(EvaluationTypes.ByName(evaluation.Implementation).CanAttachAt))
        {
            var links = await _links.LinksOf(kind.Name, evaluation.Id, ct).ConfigureAwait(false);
            if (!links.HasSucceeded(out var linksValue) || linksValue is null)
            {
                return links.PassUp<IReadOnlyList<EvaluationSubjectResponse>>();
            }

            subjects.AddRange(linksValue.Select(link => new EvaluationSubjectResponse { Kind = kind.Name, SubjectId = link.SubjectId }));
        }

        return Result<IReadOnlyList<EvaluationSubjectResponse>>.Succeeded(subjects);
    }
}
