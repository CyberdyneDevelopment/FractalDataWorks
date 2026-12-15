using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Abstractions.Results;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Policies;

/// <summary>A HoldNewRuns policy (FDW-9493). Refuses new runs: while the rule's criteria hold, for the minutes the policy states, or until a person releases the hold.</summary>
public sealed class HoldNewRunsPolicy : PolicyBase<HoldNewRunsPolicyConfiguration>
{
    private readonly IPolicyHolds? _holds;

    /// <summary>Initializes a new instance of the <see cref="HoldNewRunsPolicy"/> class.</summary>
    /// <param name="configuration">The policy's configuration.</param>
    /// <param name="holds">What the policy acts through; null when the host registered none, and the policy then refuses.</param>
    /// <param name="logger">The logger a failure of the policy writes to.</param>
    public HoldNewRunsPolicy(HoldNewRunsPolicyConfiguration configuration, IPolicyHolds? holds, ILogger logger)
        : base(configuration, logger)
    {
        _holds = holds;
    }

    /// <inheritdoc/>
    public override async Task<IGenericResult> Act(PolicyFiring<IEvaluationSubject> firing, CancellationToken cancellationToken = default)
    {
        var kind = HoldKinds.ByName(Configuration.HoldKind);
        if (ReferenceEquals(kind, HoldKinds.NotFound))
        {
            return Invalid(firing, $"its hold kind '{Configuration.HoldKind}' is none of the HoldKinds");
        }

        // WhileCriteriaHold keeps nothing: the gate that admits a run asks the rule each time.
        return kind.KeepsHold
            ? await Hold(firing, kind.Until(firing.Subject.At, Configuration.HoldMinutes, Logger), cancellationToken).ConfigureAwait(false)
            : GenericResult.Success();
    }

    // Keeps the hold or pause in ops.PolicyHold, from the time the rule fired until the kind's end.
    private async Task<IGenericResult> Hold(PolicyFiring<IEvaluationSubject> firing, IGenericResult<DateTimeOffset?> until, CancellationToken cancellationToken)
    {
        if (until.IsFailure)
        {
            return until;
        }

        if (_holds is null)
        {
            return ServiceMissing(firing, nameof(IPolicyHolds));
        }

        var opened = await _holds.Open(
            new PolicyHoldRequest(
                firing.Subject.TenantId, Configuration.Id, firing.Subject.Kind.Name, firing.Subject.SubjectId, firing.EvaluationName, firing.Subject.At, until.Value,
                $"{Configuration.Name} ({firing.EvaluationName})"),
            cancellationToken).ConfigureAwait(false);
        return opened.IsFailure ? opened : GenericResult.Success();
    }

    private IGenericResult Invalid(PolicyFiring<IEvaluationSubject> firing, string reason)
        => GenericResult.Failure(
            OperationsResultCodes.ByName("PolicyConfigurationInvalid"),
            Logger,
            ResultDetails.Create().With("Policy", Configuration.Name).With("Evaluation", firing.EvaluationName).With("Reason", reason));
}
