using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Abstractions.Evaluations;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Policies;

/// <summary>A Notify policy (FDW-9493). Sends the policy's notification rules once, in their order, when its rule fires.</summary>
public sealed class NotifyPolicy : PolicyBase<NotifyPolicyConfiguration>
{
    private readonly IEvaluationNotifier? _notifier;

    /// <summary>Initializes a new instance of the <see cref="NotifyPolicy"/> class.</summary>
    /// <param name="configuration">The policy's configuration.</param>
    /// <param name="notifier">What the policy acts through; null when the host registered none, and the policy then refuses.</param>
    /// <param name="logger">The logger a failure of the policy writes to.</param>
    public NotifyPolicy(NotifyPolicyConfiguration configuration, IEvaluationNotifier? notifier, ILogger logger)
        : base(configuration, logger)
    {
        _notifier = notifier;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result> Act(PolicyFiring<IEvaluationSubject> firing, CancellationToken cancellationToken = default)
    {
        if (_notifier is null)
        {
            return ServiceMissing(firing, nameof(IEvaluationNotifier));
        }

        return await _notifier.Notify(
            firing.Subject.TenantId,
            [.. Configuration.Rules.OrderBy(rule => rule.Ordinal).Select(rule => rule.NotificationRuleId)],
            Title(firing),
            firing.Reason,
            new Dictionary<string, object?>(StringComparer.Ordinal)
            {
                ["Evaluation"] = firing.EvaluationName, ["SubjectKind"] = firing.Subject.Kind.Name, ["SubjectName"] = firing.Subject.Name, ["Rule"] = firing.RuleNumber,
                ["Policy"] = Configuration.Name,
            },
            cancellationToken).ConfigureAwait(false);
    }
}
