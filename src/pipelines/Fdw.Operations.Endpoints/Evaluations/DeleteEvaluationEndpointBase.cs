using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;
using Fdw.Operations.Evaluations;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>Deletes an evaluation by name (FDW-3948). An evaluation that is attached to a subject stays until it is detached, and the refusal says so.</summary>
public abstract class DeleteEvaluationEndpointBase : CrudDeleteEndpointBase<EvaluationNameRequest>
{
    private readonly IEvaluationConfigurationProvider _evaluations;

    /// <summary>Initializes a new instance of the <see cref="DeleteEvaluationEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="evaluations">The evaluations.</param>
    protected DeleteEvaluationEndpointBase(ILogger<DeleteEvaluationEndpointBase> logger, IEvaluationConfigurationProvider evaluations)
        : base(logger)
    {
        _evaluations = evaluations;
    }

    /// <inheritdoc />
    protected override string ResourceName => "evaluations";

    /// <inheritdoc />
    /// <summary>Gets the policy the route requires: any type's delete permission; the handler then holds the call to the permission of the stored type.</summary>
    protected override string DeletePolicy => EvaluationPermissions.AnyOf(EvaluationTypes.All().Values, EvaluationPermissions.Delete);

    /// <inheritdoc />
    protected override string GetResourceIdentifier(EvaluationNameRequest request) => request.Name;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<bool>> CheckExistsForDelete(EvaluationNameRequest request, CancellationToken ct)
    {
        var existing = await _evaluations.Get(request.Name, ct).ConfigureAwait(false);
        if (!existing.HasSucceeded(out var existingValue))
        {
            return existing.PassUp<bool>();
        }

        if (existingValue is not { } evaluation)
        {
            return Result<bool>.Succeeded(false);
        }

        var allowed = await EvaluationAccess.Require(HttpContext, evaluation.Implementation, EvaluationPermissions.Delete, Logger).ConfigureAwait(false);
        return allowed.IsSuccess ? Result<bool>.Succeeded(true) : allowed.PassUp<bool>();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override Task<Result> Delete(EvaluationNameRequest request, CancellationToken ct)
    {
        EvaluationEndpointLog<CrudDeleteEndpointBase<EvaluationNameRequest>>.Deleting(Logger, request.Name);
        return _evaluations.Delete(request.Name, ct);
    }
}
