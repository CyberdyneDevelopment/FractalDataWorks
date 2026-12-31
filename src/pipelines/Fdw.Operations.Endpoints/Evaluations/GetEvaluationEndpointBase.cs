using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;
using Fdw.Operations.Evaluations;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>Reads one evaluation by name, with its rules (FDW-3948).</summary>
public abstract class GetEvaluationEndpointBase : CrudGetEndpointBase<EvaluationNameRequest, EvaluationPayload>
{
    private readonly IEvaluationConfigurationProvider _evaluations;

    /// <summary>Initializes a new instance of the <see cref="GetEvaluationEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="evaluations">The evaluations.</param>
    protected GetEvaluationEndpointBase(ILogger<GetEvaluationEndpointBase> logger, IEvaluationConfigurationProvider evaluations)
        : base(logger)
    {
        _evaluations = evaluations;
    }

    /// <inheritdoc />
    protected override string ResourceName => "evaluations";

    /// <summary>Gets the policy the route requires: any type's read permission; the handler then holds the call to the permission of the type it reads.</summary>
    protected override string ReadPolicy => EvaluationPermissions.AnyOf(EvaluationTypes.All().Values, EvaluationPermissions.Read);

    /// <inheritdoc />
    protected override string GetResourceIdentifier(EvaluationNameRequest request) => request.Name;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<EvaluationPayload?>> FindByIdentifier(EvaluationNameRequest request, CancellationToken ct)
    {
        var found = await EvaluationReads.Find(_evaluations, request.Name, Logger, ct).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue) || foundValue is not { } evaluation)
        {
            return found;
        }

        var allowed = await EvaluationAccess.Require(HttpContext, evaluation.Type, EvaluationPermissions.Read, Logger).ConfigureAwait(false);
        return allowed.IsSuccess ? found : allowed.PassUp<EvaluationPayload?>();
    }
}
