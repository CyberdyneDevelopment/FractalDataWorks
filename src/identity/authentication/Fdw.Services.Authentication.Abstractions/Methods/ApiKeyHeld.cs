using System;

namespace Fdw.Services.Authentication.Abstractions.Methods;

/// <summary>A key a user holds (FDW-8372), as a list shows it; never the raw key.</summary>
public sealed class ApiKeyHeld
{
    /// <summary>Gets the key's identity.</summary>
    public required Guid KeyId { get; init; }

    /// <summary>Gets the key's label.</summary>
    public required string Label { get; init; }

    /// <summary>Gets the key's prefix.</summary>
    public required string Prefix { get; init; }

    /// <summary>Gets when the key was made.</summary>
    public required DateTime CreatedAt { get; init; }

    /// <summary>Gets when the key expires; null when it does not.</summary>
    public DateTime? ExpiresAt { get; init; }

    /// <summary>Gets when the key was last used; null when it never was.</summary>
    public DateTime? LastUsedAt { get; init; }
}
