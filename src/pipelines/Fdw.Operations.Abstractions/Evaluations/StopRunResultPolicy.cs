using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>Stops the run the values were measured in; its records end Cancelled and the run message carries the reason.</summary>
[TypeOption(typeof(ResultPolicies), "StopRun")]
public sealed class StopRunResultPolicy : ResultPolicyBase
{
    /// <summary>Initializes a new instance of the <see cref="StopRunResultPolicy"/> class.</summary>
    public StopRunResultPolicy() : base("StopRun", "Stops the run the values were measured in; its records end Cancelled and the run message carries the reason.", needsPolicy: false, needsNotificationRules: false, actsOnRun: true)
    {
    }

    /// <inheritdoc/>
    public override async Task<IGenericResult> Handle(EscalationFiring firing, IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)
    {
        if (firing.Subject.RunId is not { } runId)
        {
            return EscalationFailures.RunMissing(firing, Name, logger);
        }

        if (EscalationServices.Find<IRunStopper>(services) is not { } stopper)
        {
            return EscalationFailures.ServiceMissing(firing, Name, nameof(IRunStopper), logger);
        }

        return await stopper.Stop(runId, firing.Reason, cancellationToken).ConfigureAwait(false);
    }
}
