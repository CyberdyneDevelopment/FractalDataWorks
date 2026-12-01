using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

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
    protected override string DeletePolicy => "evaluations:write";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(EvaluationNameRequest request) => request.Name;

    /// <inheritdoc />
    protected override async Task<IGenericResult<bool>> CheckExistsForDelete(EvaluationNameRequest request, CancellationToken ct)
    {
        var existing = await _evaluations.Get(request.Name, ct).ConfigureAwait(false);
        return existing.IsFailure ? existing.ToNewResult<bool>() : GenericResult<bool>.Success(existing.Value is not null);
    }

    /// <inheritdoc />
    protected override Task<IGenericResult> Delete(EvaluationNameRequest request, CancellationToken ct)
    {
        EvaluationEndpointLog.Deleting(Logger, request.Name);
        return _evaluations.Delete(request.Name, ct);
    }
}
