using System;

namespace Fdw.Operations.Endpoints.Policies;

/// <summary>The policy a route acts on, by its Id (FDW-9493).</summary>
public sealed class PolicyIdRequest
{
    /// <summary>Gets or sets the policy's Id.</summary>
    public Guid Id { get; set; }
}
