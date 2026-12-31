using System;
using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Microsoft.AspNetCore.Http;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Operations.Evaluations;
using Fdw.Results;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>Detaches an evaluation from a subject (FDW-3948). The link is retired; the evaluation and its rules stay.</summary>
public abstract class DetachEvaluationEndpointBase : Endpoint<EvaluationSubjectRequest>
{
    private readonly IEvaluationLinks _links;
    private readonly IEvaluationConfigurationProvider _evaluations;
    private readonly ILogger<DetachEvaluationEndpointBase> _logger;

    /// <summary>Initializes a new instance of the <see cref="DetachEvaluationEndpointBase"/> class.</summary>
    /// <param name="links">The evaluation links.</param>
    /// <param name="evaluations">The stored evaluations, whose type states the permission needed.</param>
    /// <param name="logger">The logger.</param>
    protected DetachEvaluationEndpointBase(IEvaluationLinks links, IEvaluationConfigurationProvider evaluations, ILogger<DetachEvaluationEndpointBase>? logger)
    {
        _links = links;
        _evaluations = evaluations;
        _logger = logger ?? NullLogger<DetachEvaluationEndpointBase>.Instance;
    }

    /// <summary>Gets the policy the route requires: any type's write permission; the handler then holds the call to the permission of the evaluation's type.</summary>
    protected virtual string WritePolicy => EvaluationPermissions.AnyOf(EvaluationTypes.All().Values, EvaluationPermissions.Write);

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
        EvaluationEndpointLog<DetachEvaluationEndpointBase>.Detaching(_logger, req.Name, req.Kind, req.SubjectId.ToString("D"));
        // The permission is the type's, so the stored evaluation is read first; one that is not stored is left to the links to refuse.
        var stored = await _evaluations.Get(req.Name, ct).ConfigureAwait(false);
        Result allowed = !stored.HasSucceeded(out var storedValue) || storedValue is not { } evaluation
            ? stored.PassUp()
            : await EvaluationAccess.Require(HttpContext, evaluation.Implementation, EvaluationPermissions.Write, _logger).ConfigureAwait(false);
        if (!allowed.IsSuccess)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(allowed, HttpContext)).ConfigureAwait(false);
            return;
        }

        var result = await _links.Detach(req.Kind, req.SubjectId, req.Name, ct).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.NoContentAsync(ct).ConfigureAwait(false);
    }
}
