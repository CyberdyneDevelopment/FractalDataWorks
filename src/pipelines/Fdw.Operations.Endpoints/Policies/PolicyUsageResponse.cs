using System;

namespace Fdw.Operations.Endpoints.Policies;

/// <summary>A rule of an evaluation that fires a policy (FDW-9493).</summary>
public sealed class PolicyUsageResponse
{
    /// <summary>Gets or sets the evaluation's Id.</summary>
    public Guid EvaluationId { get; set; }

    /// <summary>Gets or sets the evaluation's name.</summary>
    public string EvaluationName { get; set; } = string.Empty;

    /// <summary>Gets or sets the rule's number in the evaluation, from 1.</summary>
    public int RuleNumber { get; set; }
}
