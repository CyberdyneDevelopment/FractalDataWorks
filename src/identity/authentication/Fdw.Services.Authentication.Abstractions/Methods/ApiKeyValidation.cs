using System;
using System.Collections.Generic;
using System.Security.Claims;

namespace Fdw.Services.Authentication.Abstractions.Methods;

/// <summary>What validating a key of one kind found (FDW-8372).</summary>
public sealed class ApiKeyValidation
{
    /// <summary>Gets whether the key is valid: recognised, not revoked and not expired.</summary>
    public required bool IsValid { get; init; }

    /// <summary>Gets the key's owner.</summary>
    public required Guid UserId { get; init; }

    /// <summary>Gets how the key is told in the log: an agent key's label, or the kind.</summary>
    public required string Description { get; init; }

    /// <summary>Gets the claims a key of this kind adds beside its owner's (an agent key: agent, agentLabel, agentKeyId); none for a kind that adds none.</summary>
    public required IReadOnlyList<Claim> Claims { get; init; }
}
