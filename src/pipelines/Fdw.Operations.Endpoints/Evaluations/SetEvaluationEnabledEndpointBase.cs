using System.Threading;
using System.Threading.Tasks;
using FastEndpoints;
using Fdw.Operations.Abstractions.Results;
using Fdw.Results;
using Fdw.Web.RestEndpoints.ErrorMapping;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Fdw.Operations.Evaluations;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>
/// Turns an evaluation on or off (FDW-9546): the stored evaluation is read whole, its IsEnabled set, and written back as a new version, so its configuration and rules are kept
/// as they are and the request does not restate them. A disabled evaluation stays attached and is not judged.
/// </summary>
public abstract class SetEvaluationEnabledEndpointBase : Endpoint<SetEvaluationEnabledRequest, EvaluationSummaryResponse>
{
    private readonly IEvaluationConfigurationProvider _evaluations;
    private readonly ILogger<SetEvaluationEnabledEndpointBase> _logger;

    /// <summary>Initializes a new instance of the <see cref="SetEvaluationEnabledEndpointBase"/> class.</summary>
    /// <param name="evaluations">The evaluations.</param>
    /// <param name="logger">The logger.</param>
    protected SetEvaluationEnabledEndpointBase(IEvaluationConfigurationProvider evaluations, ILogger<SetEvaluationEnabledEndpointBase>? logger)
    {
        _evaluations = evaluations;
        _logger = logger ?? NullLogger<SetEvaluationEnabledEndpointBase>.Instance;
    }

    /// <summary>Gets the policy the route requires: any type's write permission; the handler then holds the call to the permission of the evaluation's type.</summary>
    protected virtual string WritePolicy => EvaluationPermissions.AnyOf(EvaluationTypes.All().Values, EvaluationPermissions.Write);

    /// <inheritdoc />
    public override void Configure()
    {
        Patch("/evaluations/{Id}/enabled");
        Policies(WritePolicy);
        Description(x => x.WithTags("evaluations"));
        Summary(s =>
        {
            s.Summary = "Turn an evaluation on or off";
            s.Description = "Sets whether the evaluation is judged, from {\"isEnabled\": true|false}, keeping its configuration and rules. A disabled evaluation stays attached and is not judged.";
        });
        ConfigureEndpoint();
    }

    /// <summary>Override to add tags or additional endpoint configuration.</summary>
    protected virtual void ConfigureEndpoint()
    {
    }

    /// <inheritdoc />
    public override async Task HandleAsync(SetEvaluationEnabledRequest req, CancellationToken ct)
    {
        var result = await Set(req, ct).ConfigureAwait(false);
        if (!result.HasSucceeded(out var resultValue) || resultValue is not { } summary)
        {
            await Send.ResultAsync(ResultHttpStatusMapper.Answer(result, HttpContext)).ConfigureAwait(false);
            return;
        }

        await Send.OkAsync(summary, ct).ConfigureAwait(false);
    }

    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    private async Task<Result<EvaluationSummaryResponse>> Set(SetEvaluationEnabledRequest req, CancellationToken ct)
    {
        if (req.IsEnabled is not { } isEnabled)
        {
            return EvaluationRefusal.Of<EvaluationSummaryResponse>(req.Id.ToString("D"), "it does not state isEnabled", _logger);
        }

        var stored = await _evaluations.Get(req.Id, ct).ConfigureAwait(false);
        if (!stored.HasSucceeded(out var storedValue))
        {
            return stored.PassUp<EvaluationSummaryResponse>();
        }

        if (storedValue is not { } evaluation)
        {
            return Failure.From(OperationsResultCodes.ByName("EvaluationNotFound"), _logger, ResultDetails.Create().With("Evaluation", req.Id.ToString("D")));
        }

        var allowed = await EvaluationAccess.Require(HttpContext, evaluation.Implementation, EvaluationPermissions.Write, _logger).ConfigureAwait(false);
        if (!allowed.IsSuccess)
        {
            return allowed.PassUp<EvaluationSummaryResponse>();
        }

        EvaluationEndpointLog<SetEvaluationEnabledEndpointBase>.SettingEnabled(_logger, evaluation.Name, isEnabled);
        evaluation.IsEnabled = isEnabled;
        var saved = await _evaluations.Update(evaluation, EvaluationDomain.Name, evaluation.Implementation, evaluation.Name, ct).ConfigureAwait(false);
        return !saved.IsSuccess
            ? saved.PassUp<EvaluationSummaryResponse>()
            : Result<EvaluationSummaryResponse>.Succeeded(EvaluationMapper.ToSummary(evaluation));
    }
}
