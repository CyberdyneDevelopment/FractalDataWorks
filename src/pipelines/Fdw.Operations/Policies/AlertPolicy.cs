using System.Threading;
using System.Threading.Tasks;
using Fdw.Operations.Abstractions.Policies;
using Fdw.Operations.Abstractions.Escalation;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Policies;

/// <summary>A Alert policy (FDW-9493). Raises an alert that walks the policy's levels until a person acknowledges or resolves it (the escalation policy before 1.9).</summary>
public sealed class AlertPolicy : PolicyBase<AlertPolicyConfiguration>
{
    private readonly IEscalationAlerts? _alerts;

    /// <summary>Initializes a new instance of the <see cref="AlertPolicy"/> class.</summary>
    /// <param name="configuration">The policy's configuration.</param>
    /// <param name="alerts">What the policy acts through; null when the host registered none, and the policy then refuses.</param>
    /// <param name="logger">The logger a failure of the policy writes to.</param>
    public AlertPolicy(AlertPolicyConfiguration configuration, IEscalationAlerts? alerts, ILogger logger)
        : base(configuration, logger)
    {
        _alerts = alerts;
    }

    /// <inheritdoc/>
    [ReturnsResultCodeRange(20000, 139999)]
    [ReturnsResultCodeRange(150000, 159999)]
    public override async Task<Result> Act(PolicyFiring<IEvaluationSubject> firing, CancellationToken cancellationToken = default)
    {
        if (_alerts is null)
        {
            return ServiceMissing(firing, nameof(IEscalationAlerts));
        }

        var opened = await _alerts.Open(
            new EscalationAlertRequest(firing.Subject.TenantId, firing.Subject.Kind.Name, firing.Subject.Name, firing.EvaluationName, Configuration.Id, Title(firing), firing.Reason),
            cancellationToken).ConfigureAwait(false);
        return opened.HasSucceeded(out _) ? Result.Succeeded() : opened.PassUp();
    }
}
