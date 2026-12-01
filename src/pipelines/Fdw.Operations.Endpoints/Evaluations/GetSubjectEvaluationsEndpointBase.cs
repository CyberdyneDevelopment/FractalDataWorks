using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>Lists the evaluations attached to a subject (FDW-3948), enabled or not, each as a list shows it.</summary>
public abstract class GetSubjectEvaluationsEndpointBase : Endpoint<SubjectEvaluationsRequest, EvaluationSummaryResponse[]>
{
    private readonly IEvaluationLinks _links;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="GetSubjectEvaluationsEndpointBase"/> class.</summary>
    /// <param name="links">The evaluation links.</param>
    /// <param name="logger">The logger.</param>
    protected GetSubjectEvaluationsEndpointBase(IEvaluationLinks links, ILogger<GetSubjectEvaluationsEndpointBase>? logger)
    {
        _links = links;
        _logger = logger ?? NullLogger<GetSubjectEvaluationsEndpointBase>.Instance;
    }

    /// <summary>Gets the policy a caller holds to read what is attached.</summary>
    protected virtual string ReadPolicy => "evaluations:read";

    /// <inheritdoc />
    public override void Configure()
    {
        Get("/subjects/{Kind}/{SubjectId}/evaluations");
        Policies(ReadPolicy);
        Description(x => x.WithTags("evaluations"));
        Summary(s => s.Summary = "List the evaluations attached to a subject");
        ConfigureEndpoint();
    }

    /// <summary>Override to add tags or additional endpoint configuration.</summary>
    protected virtual void ConfigureEndpoint()
    {
    }

    /// <inheritdoc />
    public override async Task HandleAsync(SubjectEvaluationsRequest req, CancellationToken ct)
    {
        EvaluationEndpointLog.ReadingSubject(_logger, req.Kind, req.SubjectId.ToString("D"));
        var result = await _links.EvaluationsOf(req.Kind, req.SubjectId, ct).ConfigureAwait(false);
        if (result.IsFailure || result.Value is null)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync([.. result.Value.Select(EvaluationMapper.ToSummary)], ct).ConfigureAwait(false);
    }
}
