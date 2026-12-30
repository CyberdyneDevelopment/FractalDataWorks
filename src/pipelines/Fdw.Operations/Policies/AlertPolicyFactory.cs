using Fdw.Operations.Abstractions.Escalation;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Policies;

/// <summary>Builds Alert policies (FDW-9493). Scoped: the services a policy acts through are the caller's.</summary>
public sealed class AlertPolicyFactory : PolicyFactoryBase<AlertPolicy, AlertPolicyConfiguration>
{
    private readonly IEscalationAlerts? _alerts;

    /// <summary>Initializes a new instance of the <see cref="AlertPolicyFactory"/> class.</summary>
    /// <param name="logger">The logger the factory and its policies write to.</param>
    /// <param name="alerts">What the policy acts through, when the host registered it.</param>
    public AlertPolicyFactory(ILogger<AlertPolicyFactory> logger, IEscalationAlerts? alerts = null)
        : base(logger)
    {
        _alerts = alerts;
    }

    /// <inheritdoc/>
    protected override AlertPolicy Build(AlertPolicyConfiguration configuration) => new(configuration, _alerts, Logger);
}
