namespace Fdw.Services.Configuration;

/// <summary>Whether the reads of a scope also answer what the platform's own tenants share. Each scope states it; there is no default.</summary>
public sealed class PlatformMembers
{
    private PlatformMembers(bool areIncluded)
    {
        AreIncluded = areIncluded;
    }

    /// <summary>Gets the statement that a scope's reads also answer platform-wide members.</summary>
    public static PlatformMembers Included { get; } = new(true);

    /// <summary>Gets the statement that a scope's reads answer the scope's own members only.</summary>
    public static PlatformMembers LeftOut { get; } = new(false);

    /// <summary>Gets whether platform-wide members are answered.</summary>
    public bool AreIncluded { get; }
}
