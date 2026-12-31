using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Operations.Abstractions.Results;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Policies;

/// <summary>A PauseSchedule policy (FDW-9493). Pauses the schedule: until a person enables it again, or for the minutes the policy states; a run it already started finishes.</summary>
public sealed class PauseSchedulePolicy : PolicyBase<PauseSchedulePolicyConfiguration>
{
    private readonly ISchedulePauser? _pauser;
    private readonly IPolicyHolds? _holds;

    /// <summary>Initializes a new instance of the <see cref="PauseSchedulePolicy"/> class.</summary>
    /// <param name="configuration">The policy's configuration.</param>
    /// <param name="pauser">What the policy acts through; null when the host registered none, and the policy then refuses.</param>
    /// <param name="holds">What the policy acts through; null when the host registered none, and the policy then refuses.</param>
    /// <param name="logger">The logger a failure of the policy writes to.</param>
    public PauseSchedulePolicy(PauseSchedulePolicyConfiguration configuration, ISchedulePauser? pauser, IPolicyHolds? holds, ILogger logger)
        : base(configuration, logger)
    {
        _pauser = pauser;
        _holds = holds;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result> Act(PolicyFiring<IEvaluationSubject> firing, CancellationToken cancellationToken = default)
    {
        var kind = PauseKinds.ByName(Configuration.PauseKind);
        if (ReferenceEquals(kind, PauseKinds.NotFound))
        {
            return Invalid(firing, $"its pause kind '{Configuration.PauseKind}' is none of the PauseKinds");
        }

        if (!kind.KeepsHold)
        {
            return _pauser is null
                ? ServiceMissing(firing, nameof(ISchedulePauser))
                : await _pauser.Pause(firing, cancellationToken).ConfigureAwait(false);
        }

        return await Hold(firing, kind.Until(firing.Subject.At, Configuration.PauseMinutes, Logger), cancellationToken).ConfigureAwait(false);
    }

    // Keeps the hold or pause in ops.PolicyHold, from the time the rule fired until the kind's end.
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    [ReturnsCodesOfArgument(nameof(until))]
    private async Task<Result> Hold(PolicyFiring<IEvaluationSubject> firing, Result<DateTimeOffset?> until, CancellationToken cancellationToken)
    {
        if (!until.HasSucceeded(out var untilValue))
        {
            return until.PassUp();
        }

        if (_holds is null)
        {
            return ServiceMissing(firing, nameof(IPolicyHolds));
        }

        var opened = await _holds.Open(
            new PolicyHoldRequest(
                firing.Subject.TenantId, Configuration.Id, firing.Subject.Kind.Name, firing.Subject.SubjectId, firing.EvaluationName, firing.Subject.At, untilValue,
                $"{Configuration.Name} ({firing.EvaluationName})"),
            cancellationToken).ConfigureAwait(false);
        return opened.HasSucceeded(out _) ? Result.Succeeded() : opened.PassUp();
    }

    [ReturnsResultCodes(20024)]
    private Result Invalid(PolicyFiring<IEvaluationSubject> firing, string reason)
        => Failure.From(
            OperationsResultCodes.ByName("PolicyConfigurationInvalid"),
            Logger,
            ResultDetails.Create().With("Policy", Configuration.Name).With("Evaluation", firing.EvaluationName).With("Reason", reason));
}
