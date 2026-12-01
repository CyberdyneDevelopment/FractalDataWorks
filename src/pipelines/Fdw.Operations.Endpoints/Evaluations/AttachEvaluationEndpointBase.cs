using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>Attaches an evaluation to a subject (FDW-3948) of the kind the evaluation judges. The subject is named by its kind and its Id in its domain table. An evaluation attaches to a subject once.</summary>
public abstract class AttachEvaluationEndpointBase : Endpoint<EvaluationSubjectRequest>
{
    private readonly IEvaluationLinks _links;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="AttachEvaluationEndpointBase"/> class.</summary>
    /// <param name="links">The evaluation links.</param>
    /// <param name="logger">The logger.</param>
    protected AttachEvaluationEndpointBase(IEvaluationLinks links, ILogger<AttachEvaluationEndpointBase>? logger)
    {
        _links = links;
        _logger = logger ?? NullLogger<AttachEvaluationEndpointBase>.Instance;
    }

    /// <summary>Gets the policy a caller holds to change what is attached.</summary>
    protected virtual string WritePolicy => "evaluations:write";

    /// <inheritdoc />
    public override void Configure()
    {
        Post("/evaluations/{Name}/subjects/{Kind}/{SubjectId}");
        Policies(WritePolicy);
        Description(x => x.WithTags("evaluations"));
        Summary(s => s.Summary = "Attach an evaluation to a subject");
        ConfigureEndpoint();
    }

    /// <summary>Override to add tags or additional endpoint configuration.</summary>
    protected virtual void ConfigureEndpoint()
    {
    }

    /// <inheritdoc />
    public override async Task HandleAsync(EvaluationSubjectRequest req, CancellationToken ct)
    {
        EvaluationEndpointLog.Attaching(_logger, req.Name, req.Kind, req.SubjectId.ToString("D"));
        var result = await _links.Attach(req.Kind, req.SubjectId, req.Name, ct).ConfigureAwait(false);
        if (result.IsFailure)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.NoContentAsync(ct).ConfigureAwait(false);
    }
}
