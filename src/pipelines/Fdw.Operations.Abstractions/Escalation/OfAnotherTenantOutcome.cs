using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Escalation;

/// <summary>The policy belongs to another tenant than the subject and is not one of the platform's; no alert was opened.</summary>
[TypeOption(typeof(EscalationOpenOutcomes), "OfAnotherTenant")]
public sealed class OfAnotherTenantOutcome : EscalationOpenOutcomeBase
{
    /// <summary>Initializes a new instance of the <see cref="OfAnotherTenantOutcome"/> class.</summary>
    public OfAnotherTenantOutcome()
        : base(4, "OfAnotherTenant")
    {
    }
}
