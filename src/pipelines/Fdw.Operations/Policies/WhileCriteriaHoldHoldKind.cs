using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Policies;

/// <summary>Refuses new runs while the rule's criteria hold: the gate that admits a run asks the rule, so no hold is kept.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(HoldKinds), "WhileCriteriaHold")]
public sealed class WhileCriteriaHoldHoldKind : HoldKindBase
{
    /// <summary>Initializes a new instance of the <see cref="WhileCriteriaHoldHoldKind"/> class.</summary>
    public WhileCriteriaHoldHoldKind()
        : base("WhileCriteriaHold", "Refuses new runs while the rule's criteria hold: the gate that admits a run asks the rule, so no hold is kept.", keepsHold: false, takesMinutes: false)
    {
    }
}
