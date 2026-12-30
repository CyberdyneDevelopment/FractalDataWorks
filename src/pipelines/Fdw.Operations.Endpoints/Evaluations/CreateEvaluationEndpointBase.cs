using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>
/// Creates an evaluation (FDW-3948) of a type, with its rules. What cannot be judged is refused before anything is stored: a rule that names a value the type does not report, a
/// policy that does not exist or cannot act on what the evaluation judges, or criteria that do not parse.
/// </summary>
public abstract class CreateEvaluationEndpointBase : CrudCreateEndpointBase<EvaluationPayload, EvaluationPayload>
{
    private readonly IEvaluationConfigurationProvider _evaluations;
    private readonly IPolicies _policies;
    private readonly IEvaluationServiceProvider _evaluators;

    /// <summary>Initializes a new instance of the <see cref="CreateEvaluationEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="evaluations">The evaluations.</param>
    /// <param name="policies">The policies the rules fire, each checked to exist and to act on what the evaluation's type judges (FDW-9493).</param>
    /// <param name="evaluators">Builds the evaluator of the configuration through its type's factory, which refuses a value its type does not take (FDW-9546).</param>
    protected CreateEvaluationEndpointBase(
        ILogger<CreateEvaluationEndpointBase> logger, IEvaluationConfigurationProvider evaluations, IPolicies policies, IEvaluationServiceProvider evaluators)
        : base(logger)
    {
        _evaluations = evaluations;
        _policies = policies;
        _evaluators = evaluators;
    }

    /// <inheritdoc />
    protected override string ResourceName => "evaluations";

    /// <summary>Gets the policy the route requires: any type's write permission; the handler then holds the call to the permission of the type it states.</summary>
    protected override string WritePolicy => EvaluationPermissions.AnyOf(EvaluationTypes.All().Values, EvaluationPermissions.Write);

    /// <inheritdoc />
    protected override string EndpointSummary => "Create an evaluation";

    /// <inheritdoc />
    protected override string EndpointDescription =>
        "Creates an evaluation of a type from GET /evaluations/types, with the configuration that type takes (its configurationFields) and rules judged in the order given. A rule is criteria over the values the type reports and the Id of the policy that fires when they hold (GET /policies?forEvaluationType=). An evaluation is attached to a subject separately.";

    /// <inheritdoc />
    protected override string GetResourceName(EvaluationPayload request) => request.Name;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<bool>> CheckExists(EvaluationPayload request, CancellationToken ct)
    {
        // Before the name is looked up: a caller that may not create this type learns nothing of what is stored.
        var allowed = await EvaluationAccess.Require(HttpContext, request.Type, EvaluationPermissions.Write, Logger).ConfigureAwait(false);
        if (!allowed.IsSuccess)
        {
            return allowed.PassUp<bool>();
        }

        var existing = await _evaluations.Get(request.Name, ct).ConfigureAwait(false);
        if (existing.IsNone)
            return Result<bool>.Succeeded(false);

        if (!existing.HasSucceeded(out _))
            return existing.PassUp<bool>();

        return Result<bool>.Succeeded(true);
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<EvaluationPayload>> Create(EvaluationPayload request, CancellationToken ct)
    {
        var built = EvaluationMapper.ToConfiguration(request, Guid.CreateVersion7(), Logger);
        if (!built.HasSucceeded(out var builtValue) || builtValue is not { } configuration)
        {
            return built.PassUp<EvaluationPayload>();
        }

        var checkedSave = await EvaluationSaveChecks.Check(configuration, _policies, _evaluators, HttpContext.RequestServices, Logger, ct).ConfigureAwait(false);
        if (!checkedSave.IsSuccess)
        {
            return checkedSave.PassUp<EvaluationPayload>();
        }

        EvaluationEndpointLog<CrudCreateEndpointBase<EvaluationPayload, EvaluationPayload>>.Creating(Logger, configuration.Implementation, request.Name, request.Rules.Count);
        var saved = await _evaluations.Create(configuration, EvaluationDomain.Name, configuration.Implementation, request.Name, ct).ConfigureAwait(false);
        return !saved.IsSuccess
            ? saved.PassUp<EvaluationPayload>()
            : await EvaluationReads.Read(_evaluations, request.Name, Logger, ct).ConfigureAwait(false);
    }

    /// <inheritdoc />
    protected override Task SendCreatedResponse(EvaluationPayload detail, CancellationToken ct) => Send.ResponseAsync(detail, 201, ct);
}
