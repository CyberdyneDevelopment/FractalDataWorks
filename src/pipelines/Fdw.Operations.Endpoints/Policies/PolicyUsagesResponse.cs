using System.Collections.Generic;

namespace Fdw.Operations.Endpoints.Policies;

/// <summary>The rules that fire a policy (FDW-9493): a policy with any is not deleted.</summary>
public sealed class PolicyUsagesResponse
{
    /// <summary>Gets or sets the rules, in evaluation name and rule order.</summary>
    public IReadOnlyList<PolicyUsageResponse> Usages { get; set; } = [];
}
