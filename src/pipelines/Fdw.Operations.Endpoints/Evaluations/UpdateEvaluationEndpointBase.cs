using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>
/// Replaces an evaluation (FDW-3948): its description, whether it is judged, and the whole list of its rules. The request states all of them; a rule it leaves out is gone. An evaluation
/// keeps its type: an evaluation of another type is another evaluation.
/// </summary>
public abstract class UpdateEvaluationEndpointBase : CrudUpdateEndpointBase<EvaluationPayload, EvaluationPayload>
{
    private readonly IEvaluationConfigurationProvider _evaluations;

    /// <summary>Initializes a new instance of the <see cref="UpdateEvaluationEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="evaluations">The evaluations.</param>
    protected UpdateEvaluationEndpointBase(ILogger<UpdateEvaluationEndpointBase> logger, IEvaluationConfigurationProvider evaluations)
        : base(logger)
    {
        _evaluations = evaluations;
    }

    /// <inheritdoc />
    protected override string ResourceName => "evaluations";


    /// <inheritdoc />
    protected override string EndpointSummary => "Replace an evaluation";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(EvaluationPayload request) => request.Name;

    /// <inheritdoc />
    protected override Task<IGenericResult<EvaluationPayload?>> FindForUpdate(EvaluationPayload request, CancellationToken ct) =>
        EvaluationReads.Find(_evaluations, request.Name, Logger, ct);

    /// <inheritdoc />
    protected override async Task<IGenericResult<EvaluationPayload>> Update(EvaluationPayload request, EvaluationPayload existing, CancellationToken ct)
    {
        if (!string.Equals(request.Type, existing.Type, StringComparison.Ordinal))
        {
            return EvaluationRefusal.Of<EvaluationPayload>(request.Name, $"its type is '{existing.Type}' and cannot become '{request.Type}'; make another evaluation", Logger);
        }

        var stored = await _evaluations.Get(request.Name, ct).ConfigureAwait(false);
        if (stored.IsFailure || stored.Value is null)
        {
            return stored.IsFailure
                ? stored.ToNewResult<EvaluationPayload>()
                : EvaluationRefusal.Of<EvaluationPayload>(request.Name, "it was deleted while the request was handled", Logger);
        }

        var built = EvaluationMapper.ToConfiguration(request, stored.Value.Id, Logger);
        if (built.IsFailure || built.Value is null)
        {
            return built.ToNewResult<EvaluationPayload>();
        }

        var judged = EvaluationDefinitions.From(built.Value, Logger);
        if (judged.IsFailure)
        {
            return judged.ToNewResult<EvaluationPayload>();
        }

        EvaluationEndpointLog.Replacing(Logger, request.Name, request.Rules.Count);
        var saved = await _evaluations.Update(built.Value, EvaluationDomain.Name, request.Type, request.Name, ct).ConfigureAwait(false);
        return saved.IsFailure
            ? saved.ToNewResult<EvaluationPayload>()
            : await EvaluationReads.Read(_evaluations, request.Name, Logger, ct).ConfigureAwait(false);
    }
}
