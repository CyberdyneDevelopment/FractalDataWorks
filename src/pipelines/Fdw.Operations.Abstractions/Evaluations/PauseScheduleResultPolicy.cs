using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>Pauses the schedule until a person enables it again; a run it already started finishes (FDW-6144).</summary>
[TypeOption(typeof(ResultPolicies), "PauseSchedule")]
public sealed class PauseScheduleResultPolicy : ResultPolicyBase
{
    /// <summary>Initializes a new instance of the <see cref="PauseScheduleResultPolicy"/> class.</summary>
    public PauseScheduleResultPolicy() : base("PauseSchedule", "Pauses the schedule until a person enables it again; a run it already started finishes.", needsPolicy: false, needsNotificationRules: false, actsOnRun: false)
    {
    }

    /// <inheritdoc/>
    public override async Task<IGenericResult> Handle(EscalationFiring firing, IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)
    {
        if (EscalationServices.Find<ISchedulePauser>(services) is not { } pauser)
        {
            return EscalationFailures.ServiceMissing(firing, Name, nameof(ISchedulePauser), logger);
        }

        return await pauser.Pause(firing, cancellationToken).ConfigureAwait(false);
    }
}
