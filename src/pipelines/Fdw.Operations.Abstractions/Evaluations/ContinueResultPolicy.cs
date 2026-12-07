using System;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Operations.Abstractions.Evaluations;

/// <summary>
/// Goes on to the next step and escalates nothing (FDW-7944). A rule that names it says "when these criteria hold, carry on": the evaluation reports that the rule matched,
/// and firing it does nothing else. It is the result policy for an evaluation whose answer is only which way a run goes next, not something to raise higher.
/// </summary>
[TypeOption(typeof(ResultPolicies), "Continue")]
public sealed class ContinueResultPolicy : ResultPolicyBase
{
    /// <summary>Initializes a new instance of the <see cref="ContinueResultPolicy"/> class.</summary>
    public ContinueResultPolicy()
        : base("Continue", "Goes on to the next step and escalates nothing; the rule is reported as matched and nothing else happens when it fires.", needsPolicy: false, needsNotificationRules: false, actsOnRun: false)
    {
    }

    /// <inheritdoc/>
    public override Task<IGenericResult> Handle(EscalationFiring firing, IServiceProvider services, ILogger logger, CancellationToken cancellationToken = default)
    {
        return Task.FromResult(GenericResult.Success());
    }
}
