using System.Collections.Generic;

namespace Fdw.Operations.Endpoints.Evaluations;

/// <summary>Every consequence a rule can fire (FDW-3948).</summary>
public sealed class ResultPoliciesResponse
{
    /// <summary>Gets or sets the consequences, by name.</summary>
    public IReadOnlyList<ResultPolicyResponse> Types { get; set; } = [];
}
