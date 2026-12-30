using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Abstractions.Results;
using Fdw.Operations.Evaluations;
using Fdw.Results;
using Fdw.Web.RestEndpoints.Crud;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>
/// Replaces an evaluation (FDW-3948): its description, whether it is judged, its configuration and the whole list of its rules. The request states all of them; a rule it leaves
/// out is gone. An evaluation keeps its type: a request that changes it is refused (ImplementationChangeRefused), since an evaluation of another type is another evaluation.
/// </summary>
public abstract class UpdateEvaluationEndpointBase : CrudUpdateEndpointBase<EvaluationPayload, EvaluationPayload>
{
    private readonly IEvaluationConfigurationProvider _evaluations;
    private readonly IPolicies _policies;
    private readonly IEvaluationServiceProvider _evaluators;

    /// <summary>Initializes a new instance of the <see cref="UpdateEvaluationEndpointBase"/> class.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="evaluations">The evaluations.</param>
    /// <param name="policies">The policies the rules fire, each checked to exist and to act on what the evaluation's type judges (FDW-9493).</param>
    /// <param name="evaluators">Builds the evaluator of the configuration through its type's factory, which refuses a value its type does not take (FDW-9546).</param>
    protected UpdateEvaluationEndpointBase(
        ILogger<UpdateEvaluationEndpointBase> logger, IEvaluationConfigurationProvider evaluations, IPolicies policies, IEvaluationServiceProvider evaluators)
        : base(logger)
    {
        _evaluations = evaluations;
        _policies = policies;
        _evaluators = evaluators;
    }

    /// <inheritdoc />
    protected override string ResourceName => "evaluations";

    /// <summary>Gets the policy the route requires: any type's write permission; the handler then holds the call to the permission of the stored type.</summary>
    protected override string WritePolicy => EvaluationPermissions.AnyOf(EvaluationTypes.All().Values, EvaluationPermissions.Write);

    /// <inheritdoc />
    protected override string EndpointSummary => "Replace an evaluation";

    /// <inheritdoc />
    protected override string GetResourceIdentifier(EvaluationPayload request) => request.Name;

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<EvaluationPayload?>> FindForUpdate(EvaluationPayload request, CancellationToken ct)
    {
        var found = await EvaluationReads.Find(_evaluations, request.Name, Logger, ct).ConfigureAwait(false);
        if (!found.HasSucceeded(out var foundValue) || foundValue is not { } evaluation)
        {
            return found;
        }

        var allowed = await EvaluationAccess.Require(HttpContext, evaluation.Type, EvaluationPermissions.Write, Logger).ConfigureAwait(false);
        return allowed.IsSuccess ? found : allowed.PassUp<EvaluationPayload?>();
    }

    /// <inheritdoc />
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    protected override async Task<Result<EvaluationPayload>> Update(EvaluationPayload request, EvaluationPayload existing, CancellationToken ct)
    {
        if (!string.Equals(request.Type, existing.Type, StringComparison.Ordinal))
        {
            return Failure.From(
                OperationsResultCodes.ByName("ImplementationChangeRefused"),
                Logger,
                ResultDetails.Create().With("Name", request.Name).With("Type", existing.Type).With("RequestedType", request.Type));
        }

        var stored = await _evaluations.Get(request.Name, ct).ConfigureAwait(false);
        if (!stored.HasSucceeded(out var storedValue) || storedValue is null)
        {
            return !stored.IsSuccess
                ? stored.PassUp<EvaluationPayload>()
                : EvaluationRefusal.Of<EvaluationPayload>(request.Name, "it was deleted while the request was handled", Logger);
        }

        var built = EvaluationMapper.ToConfiguration(request, storedValue.Id, Logger);
        if (!built.HasSucceeded(out var builtValue) || builtValue is not { } configuration)
        {
            return built.PassUp<EvaluationPayload>();
        }

        // A child row the replace keeps (an allowed value) keeps its Id, and so its description (FDW-9497).
        if (EvaluationTypes.ByName(configuration.Implementation) is IDescribesItsChildren children)
        {
            children.KeepChildren(configuration, storedValue);
        }

        var checkedSave = await EvaluationSaveChecks.Check(configuration, _policies, _evaluators, HttpContext.RequestServices, Logger, ct).ConfigureAwait(false);
        if (!checkedSave.IsSuccess)
        {
            return checkedSave.PassUp<EvaluationPayload>();
        }

        EvaluationEndpointLog<CrudUpdateEndpointBase<EvaluationPayload, EvaluationPayload>>.Replacing(Logger, request.Name, request.Rules.Count);
        var saved = await _evaluations.Update(configuration, EvaluationDomain.Name, configuration.Implementation, request.Name, ct).ConfigureAwait(false);
        return !saved.IsSuccess
            ? saved.PassUp<EvaluationPayload>()
            : await EvaluationReads.Read(_evaluations, request.Name, Logger, ct).ConfigureAwait(false);
    }
}
