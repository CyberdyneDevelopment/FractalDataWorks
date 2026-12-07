using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>Sends the notification rules the rule names once, when it matches.</summary>
[TypeOption(typeof(ResultPolicies), "Notify")]
public sealed class NotifyResultPolicy : ResultPolicyBase
{
    /// <summary>Initializes a new instance of the <see cref="NotifyResultPolicy"/> class.</summary>
    public NotifyResultPolicy() : base("Notify", "Sends the notification rules the rule names once, when it matches.", needsPolicy: false, needsNotificationRules: true, actsOnRun: false)
    {
    }

    /// <inheritdoc/>
    public override async Task<IGenericResult> Handle(EscalationFiring firing, IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)
    {
        if (EscalationServices.Find<IEvaluationNotifier>(services) is not { } notifier)
        {
            return EscalationFailures.ServiceMissing(firing, Name, nameof(IEvaluationNotifier), logger);
        }

        return await notifier.Notify(
            firing.Rule.NotificationRules, $"{firing.EvaluationName} fired on {firing.Subject.Kind} '{firing.Subject.Name}'", firing.Reason,
            new System.Collections.Generic.Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["Evaluation"] = firing.EvaluationName, ["SubjectKind"] = firing.Subject.Kind, ["SubjectName"] = firing.Subject.Name, ["Rule"] = firing.RuleNumber,
            },
            cancellationToken).ConfigureAwait(false);
    }
}
