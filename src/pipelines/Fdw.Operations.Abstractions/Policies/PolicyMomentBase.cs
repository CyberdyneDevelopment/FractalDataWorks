using Fdw.Collections;

namespace Fdw.Operations.Abstractions.Policies;

/// <summary>Base class for the options of <see cref="PolicyMoments"/> (FDW-9493), using the CRTP pattern.</summary>
public abstract class PolicyMomentBase : TypeOptionBase<PolicyMomentBase>, IPolicyMoment
{
    /// <summary>Initializes a new instance of the <see cref="PolicyMomentBase"/> class.</summary>
    /// <param name="name">The option name.</param>
    /// <param name="description">When the policy acts, as the console shows it.</param>
    /// <param name="actsWhenFired">Whether the policy acts when its rule fires.</param>
    /// <param name="holdsAtAdmission">Whether the admitting gate asks the policy's rules.</param>
    protected PolicyMomentBase(string name, string description, bool actsWhenFired, bool holdsAtAdmission)
        : base(name, name, description, "PolicyMoments")
    {
        ActsWhenFired = actsWhenFired;
        HoldsAtAdmission = holdsAtAdmission;
    }

    /// <inheritdoc/>
    public bool ActsWhenFired { get; }

    /// <inheritdoc/>
    public bool HoldsAtAdmission { get; }
}
