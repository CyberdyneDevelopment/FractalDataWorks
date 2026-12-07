using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>Raises an alert on the escalation policy the rule names; the policy walks its levels until a person acknowledges or resolves it.</summary>
[TypeOption(typeof(ResultPolicies), "Alert")]
public sealed class AlertResultPolicy : ResultPolicyBase
{
    /// <summary>Initializes a new instance of the <see cref="AlertResultPolicy"/> class.</summary>
    public AlertResultPolicy() : base("Alert", "Raises an alert on the escalation policy the rule names; the policy walks its levels until a person acknowledges or resolves it.", needsPolicy: true, needsNotificationRules: false, actsOnRun: false)
    {
    }

    /// <inheritdoc/>
    public override async Task<IGenericResult> Handle(EscalationFiring firing, IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)
    {
        if (firing.Rule.EscalationPolicy is not { Length: > 0 } policy)
        {
            return EscalationFailures.PolicyMissing(firing, Name, logger);
        }

        if (EscalationServices.Find<Escalation.IEscalationAlerts>(services) is not { } alerts)
        {
            return EscalationFailures.ServiceMissing(firing, Name, nameof(Escalation.IEscalationAlerts), logger);
        }

        var opened = await alerts.Open(
            new Escalation.EscalationAlertRequest(
                firing.Subject.TenantId, firing.Subject.Kind, firing.Subject.Name, firing.EvaluationName, policy,
                $"{firing.EvaluationName} fired on {firing.Subject.Kind} '{firing.Subject.Name}'", firing.Reason),
            cancellationToken).ConfigureAwait(false);
        return opened.IsFailure ? opened : GenericResult.Success();
    }
}
