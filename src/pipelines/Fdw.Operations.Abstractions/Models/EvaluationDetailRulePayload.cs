using System;
using System.Text.Json;

namespace Fdw.Operations.Clients.Models;

/// <summary>One rule of an evaluation: criteria over what its type reports and the policy that fires when they hold.</summary>
public sealed class EvaluationDetailRulePayload
{
    /// <summary>Gets or sets the criteria.</summary>
    public JsonElement Criteria { get; set; }

    /// <summary>Gets or sets the policy.</summary>
    public Guid PolicyId { get; set; }
}
