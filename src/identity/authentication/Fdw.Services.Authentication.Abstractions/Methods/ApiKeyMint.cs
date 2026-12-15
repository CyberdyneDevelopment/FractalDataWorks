using System;

namespace Fdw.Services.Authentication.Abstractions.Methods;

/// <summary>A key to mint for a user (FDW-8372): whose, and its label and expiry.</summary>
public sealed class ApiKeyMint
{
    /// <summary>Gets the user the key is for.</summary>
    public required Guid UserId { get; init; }

    /// <summary>Gets the user's name, which an agent key records beside its owner.</summary>
    public required string UserName { get; init; }

    /// <summary>Gets the key's label.</summary>
    public required string Label { get; init; }

    /// <summary>Gets when the key expires; null when it does not.</summary>
    public DateTime? ExpiresAt { get; init; }

    /// <summary>
    /// Gets a value indicating whether the key is created with RFC 9396 authorization details (FDW-9649). The kind stores it on the key row, so a
    /// key that states details and whose details are missing is refused when it is presented, never read as stating none (which carries
    /// everything its owner is granted).
    /// </summary>
    public required bool StatesAuthorizationDetails { get; init; }
}
