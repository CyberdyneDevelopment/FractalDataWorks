using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>Detaches an evaluation from a subject (FDW-3948). The link is retired; the evaluation and its rules stay.</summary>
public abstract class DetachEvaluationEndpointBase : Endpoint<EvaluationSubjectRequest>
{
    private readonly IEvaluationLinks _links;
    private readonly ILogger _logger;

    /// <summary>Initializes a new instance of the <see cref="DetachEvaluationEndpointBase"/> class.</summary>
    /// <param name="links">The evaluation links.</param>
    /// <param name="logger">The logger.</param>
    protected DetachEvaluationEndpointBase(IEvaluationLinks links, ILogger<DetachEvaluationEndpointBase>? logger)
    {
        _links = links;
        _logger = logger ?? NullLogger<DetachEvaluationEndpointBase>.Instance;
    }

    /// <summary>Gets the policy a caller holds to change what is attached.</summary>
    protected virtual string WritePolicy => "evaluations:write";

    /// <inheritdoc />
    public override void Configure()
    {
        Delete("/evaluations/{Name}/subjects/{Kind}/{SubjectId}");
        Policies(WritePolicy);
        Description(x => x.WithTags("evaluations"));
        Summary(s => s.Summary = "Detach an evaluation from a subject");
        ConfigureEndpoint();
    }

    /// <summary>Override to add tags or additional endpoint configuration.</summary>
    protected virtual void ConfigureEndpoint()
    {
    }

    /// <inheritdoc />
    public override async Task HandleAsync(EvaluationSubjectRequest req, CancellationToken ct)
    {
        EvaluationEndpointLog.Detaching(_logger, req.Name, req.Kind, req.SubjectId.ToString("D"));
        var result = await _links.Detach(req.Kind, req.SubjectId, req.Name, ct).ConfigureAwait(false);
        if (result.IsFailure)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.NoContentAsync(ct).ConfigureAwait(false);
    }
}
