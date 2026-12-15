using System.Collections.Generic;

namespace Fdw.Operations.Endpoints.Policies;

/// <summary>The holds and pauses policies keep open (FDW-9493).</summary>
public sealed class PolicyHoldsResponse
{
    /// <summary>Gets or sets the open holds.</summary>
    public IReadOnlyList<PolicyHoldResponse> Holds { get; set; } = [];
}
