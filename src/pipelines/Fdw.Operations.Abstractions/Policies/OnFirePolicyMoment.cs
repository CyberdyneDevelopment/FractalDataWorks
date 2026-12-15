using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Operations.Abstractions.Policies;

/// <summary>Acts when its rule fires.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(PolicyMoments), "OnFire")]
public sealed class OnFirePolicyMoment : PolicyMomentBase
{
    /// <summary>Initializes a new instance of the <see cref="OnFirePolicyMoment"/> class.</summary>
    public OnFirePolicyMoment()
        : base("OnFire", "Acts when its rule fires.", actsWhenFired: true, holdsAtAdmission: false)
    {
    }
}
