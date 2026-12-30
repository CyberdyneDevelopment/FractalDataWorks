using Fdw.Collections;

namespace Fdw.Operations.Abstractions.Policies;

/// <summary>When a policy acts (FDW-9493): as its rule fires, or where a new run or fire is admitted.</summary>
public interface IPolicyMoment : ITypeOption<int, IPolicyMoment>
{
    /// <summary>Gets whether the policy acts when its rule fires.</summary>
    bool ActsWhenFired { get; }

    /// <summary>Gets whether the gate that admits a run asks the policy's rules, so a rule whose criteria hold refuses the run.</summary>
    bool HoldsAtAdmission { get; }
}
