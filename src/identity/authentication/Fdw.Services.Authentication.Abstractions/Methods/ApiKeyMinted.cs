using System;

namespace Fdw.Services.Authentication.Abstractions.Methods;

/// <summary>A key just minted (FDW-8372); the raw key is here once and never stored.</summary>
public sealed class ApiKeyMinted
{
    /// <summary>Gets the key's identity.</summary>
    public required Guid KeyId { get; init; }

    /// <summary>Gets the raw key, shown once.</summary>
    public required string RawKey { get; init; }

    /// <summary>Gets the key's prefix, which tells it apart in a list.</summary>
    public required string Prefix { get; init; }

    /// <summary>Gets the key's label.</summary>
    public required string Label { get; init; }
}
