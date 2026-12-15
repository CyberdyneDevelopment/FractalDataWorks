using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Policies;

/// <summary>Refuses a new run while its rule's criteria hold; the gate that admits runs asks.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(PolicyMoments), "AtAdmission")]
public sealed class AtAdmissionPolicyMoment : PolicyMomentBase
{
    /// <summary>Initializes a new instance of the <see cref="AtAdmissionPolicyMoment"/> class.</summary>
    public AtAdmissionPolicyMoment()
        : base("AtAdmission", "Refuses a new run while its rule's criteria hold; the gate that admits runs asks.", actsWhenFired: false, holdsAtAdmission: true)
    {
    }
}
