using System;

namespace Fdw.Data.Abstractions;

/// <summary>An access policy a data path states, as its configuration has it.</summary>
/// <param name="PolicyName">The name of the policy, an option of the path authorization policies.</param>
/// <param name="TenantId">The tenant whose callers the policy is for, or <see langword="null"/> or a tenant of the platform's own when it is for every caller.</param>
public sealed record DataPathPolicy(string PolicyName, Guid? TenantId);
