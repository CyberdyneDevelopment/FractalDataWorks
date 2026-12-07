using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>
/// Creates an evaluation (FDW-3948) of a type, with its rules. What cannot be judged is refused before anything is stored: a rule that names a value the type does not report, an
/// escalation type that does not exist, a consequence without the policy or notification rules it needs, or criteria that do not parse.
/// </summary>
public abstract class CreateEvaluationEndpointBase : CrudCreateEndpointBase<EvaluationPayload, EvaluationPayload>
{
    private readonly IEvaluationConfigurationProvider _evaluations;

    /// <summary>Initializes a new instance of the <see cref="CreateEvaluationEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="evaluations">The evaluations.</param>
    protected CreateEvaluationEndpointBase(ILogger<CreateEvaluationEndpointBase> logger, IEvaluationConfigurationProvider evaluations)
        : base(logger)
    {
        _evaluations = evaluations;
    }

    /// <inheritdoc />
    protected override string ResourceName => "evaluations";

    /// <inheritdoc />
    protected override string EndpointSummary => "Create an evaluation";

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Creates an evaluation of a type from GET /evaluations/types, with rules judged in the order given. A rule is criteria over the values the type reports, the escalation type that fires when they hold (GET /evaluations/result-policies), and the escalation policy or notification rules that escalation needs. An evaluation is attached to a subject separately.";

    /// <inheritdoc />
    protected override string GetResourceName(EvaluationPayload request) => request.Name;

    /// <inheritdoc />
    protected override async Task<IGenericResult<bool>> CheckExists(EvaluationPayload request, CancellationToken ct)
    {
        var existing = await _evaluations.Get(request.Name, ct).ConfigureAwait(false);
        return existing.IsFailure ? existing.ToNewResult<bool>() : GenericResult<bool>.Success(existing.Value is not null);
    }

    /// <inheritdoc />
    protected override async Task<IGenericResult<EvaluationPayload>> Create(EvaluationPayload request, CancellationToken ct)
    {
        var built = EvaluationMapper.ToConfiguration(request, Guid.CreateVersion7(), Logger);
        if (built.IsFailure || built.Value is null)
        {
            return built.ToNewResult<EvaluationPayload>();
        }

        var judged = EvaluationDefinitions.From(built.Value, Logger);
        if (judged.IsFailure)
        {
            return judged.ToNewResult<EvaluationPayload>();
        }

        EvaluationEndpointLog.Creating(Logger, request.Type, request.Name, request.Rules.Count);
        var saved = await _evaluations.Save(built.Value, EvaluationDomain.Name, request.Type, request.Name, ct).ConfigureAwait(false);
        return saved.IsFailure
            ? saved.ToNewResult<EvaluationPayload>()
            : await EvaluationReads.Read(_evaluations, request.Name, Logger, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    protected override Task SendCreatedResponse(EvaluationPayload detail, CancellationToken ct) => Send.ResponseAsync(detail, 201, ct);
}
