using System.Collections.Generic;

namespace Fdw.Operations.Endpoints.Policies;

/// <summary>The policy types (FDW-9493).</summary>
public sealed class PolicyTypesResponse
{
    /// <summary>Gets or sets the types, in name order.</summary>
    public IReadOnlyList<PolicyTypeResponse> Types { get; set; } = [];
}
