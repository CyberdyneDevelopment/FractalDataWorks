using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>
/// Base class for the options of <see cref="ResultPolicies"/> (FDW-3936), using the CRTP pattern. An option is a consequence and its handler.
/// </summary>
public abstract class ResultPolicyBase : TypeOptionBase<ResultPolicyBase>, IResultPolicy
{
    /// <summary>Initializes a new instance of the <see cref="ResultPolicyBase"/> class.</summary>
    /// <param name="name">The option name.</param>
    /// <param name="description">What the consequence does, as the console shows it.</param>
    /// <param name="needsPolicy">Whether a rule must name an escalation policy.</param>
    /// <param name="needsNotificationRules">Whether a rule must name notification rules.</param>
    /// <param name="actsOnRun">Whether it acts on the run the values were measured in.</param>
    protected ResultPolicyBase(string name, string description, bool needsPolicy, bool needsNotificationRules, bool actsOnRun)
        : base(name, name, description, "ResultPolicies")
    {
        NeedsPolicy = needsPolicy;
        NeedsNotificationRules = needsNotificationRules;
        ActsOnRun = actsOnRun;
    }

    /// <inheritdoc/>
    public bool NeedsPolicy { get; }

    /// <inheritdoc/>
    public bool NeedsNotificationRules { get; }

    /// <inheritdoc/>
    public bool ActsOnRun { get; }

    /// <inheritdoc/>
    public abstract Task<IGenericResult> Handle(EscalationFiring firing, IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default);
}
