using Fdw.Data.Abstractions;

namespace Fdw.Services.Data.Builders;

/// <summary>The container a foreign key references, as the store build found it: its pass-1 entry and its wave-A node; both empty for a key that references none.</summary>
/// <param name="Built">The referenced container's configuration and fields, or <see langword="null"/> when the key references none.</param>
/// <param name="Node">The referenced container's wave-A node, or <see langword="null"/> when the key references none.</param>
internal sealed record ResolvedReference(BuiltContainer? Built, IDataContainer? Node)
{
    /// <summary>Gets the reference of a key that states no container, or one the store does not hold.</summary>
    public static ResolvedReference None { get; } = new(null, null);
}
