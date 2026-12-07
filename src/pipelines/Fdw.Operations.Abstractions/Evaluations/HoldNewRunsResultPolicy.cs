using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>
/// Refuses new runs while the rule's criteria hold (FDW-3936). A hold is a state, not an event, so firing it does nothing: the gate that admits runs asks
/// <see cref="IEvaluator.Holds"/> whether any rule naming this consequence matches, and refuses the run when one does.
/// </summary>
[TypeOption(typeof(ResultPolicies), "HoldNewRuns")]
public sealed class HoldNewRunsResultPolicy : ResultPolicyBase
{
    /// <summary>Initializes a new instance of the <see cref="HoldNewRunsResultPolicy"/> class.</summary>
    public HoldNewRunsResultPolicy()
        : base("HoldNewRuns", "Refuses new runs while the criteria hold; the gate that admits runs asks, so nothing happens when it fires.", needsPolicy: false, needsNotificationRules: false, actsOnRun: false)
    {
    }

    /// <inheritdoc/>
    public override Task<IGenericResult> Handle(EscalationFiring firing, IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(GenericResult.Success());
    }
}
