using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Fdw.Collections;

namespace Fdw.Operations.Policies;

/// <summary>The HoldNewRuns policy type (FDW-9493). Refuses new runs: while the rule's criteria hold, for the minutes the policy states, or until a person releases the hold.</summary>
[ExcludeFromCodeCoverage]
[Implementation(typeof(PolicyTypes), "HoldNewRuns")]
public sealed class HoldNewRunsPolicyType : PolicyTypeOptionBase<HoldNewRunsPolicy, HoldNewRunsPolicyFactory, HoldNewRunsPolicyConfiguration>
{
    /// <summary>Initializes a new instance of the <see cref="HoldNewRunsPolicyType"/> class.</summary>
    public HoldNewRunsPolicyType()
        : base(
            "HoldNewRuns",
            "Hold new runs",
            "Refuses new runs: while the rule's criteria hold, for the minutes the policy states, or until a person releases the hold.",
            actsOn: ["RunQueue"],
            actsAt: "AtAdmission",
            configurationFields: [
                new("HoldKind", typeof(string), true, "How long new runs are held.", [.. HoldKinds.All().Select(kind => kind.Name)]),
                new("HoldMinutes", typeof(int), false, "The minutes new runs are held, for ForDuration only.", []),
            ])
    {
    }
}
