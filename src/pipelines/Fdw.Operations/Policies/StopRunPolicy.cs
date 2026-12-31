using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Policies;

/// <summary>A StopRun policy (FDW-9493). Stops the run the values were measured in; its records end Cancelled and the run message carries the reason.</summary>
public sealed class StopRunPolicy : PolicyBase<StopRunPolicyConfiguration>
{
    private readonly IRunStopper? _stopper;

    /// <summary>Initializes a new instance of the <see cref="StopRunPolicy"/> class.</summary>
    /// <param name="configuration">The policy's configuration.</param>
    /// <param name="stopper">What the policy acts through; null when the host registered none, and the policy then refuses.</param>
    /// <param name="logger">The logger a failure of the policy writes to.</param>
    public StopRunPolicy(StopRunPolicyConfiguration configuration, IRunStopper? stopper, ILogger logger)
        : base(configuration, logger)
    {
        _stopper = stopper;
    }

    /// <inheritdoc/>
    [ReturnsResultCodes(60014)]
    [ReturnsResultCodeRange(20000, 59999)]
    [ReturnsResultCodeRange(70000, 119999)]
    public override async Task<Result> Act(PolicyFiring<IEvaluationSubject> firing, CancellationToken cancellationToken = default)
    {
        if (firing.Subject.RunId is not { } runId)
        {
            return RunMissing(firing);
        }

        if (_stopper is null)
        {
            return ServiceMissing(firing, nameof(IRunStopper));
        }

        return await _stopper.Stop(runId, firing.Reason, cancellationToken).ConfigureAwait(false);
    }
}
