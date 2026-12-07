using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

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

    /// <inheritdoc />
    protected override string GetResourceIdentifier(EvaluationNameRequest request) => request.Name;

    /// <inheritdoc />
    protected override Task<IGenericResult<EvaluationPayload?>> FindByIdentifier(EvaluationNameRequest request, CancellationToken ct) =>
        EvaluationReads.Find(_evaluations, request.Name, Logger, ct);
}
