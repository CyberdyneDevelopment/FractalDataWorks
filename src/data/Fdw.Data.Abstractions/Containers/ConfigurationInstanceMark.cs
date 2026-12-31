namespace Fdw.Data.Abstractions;

/// <summary>The mark of a container whose rows are configuration instances.</summary>
public static class ConfigurationInstanceMark
{
    /// <summary>The metadata key of the mark.</summary>
    public const string MetadataKey = "HoldsConfigurationInstances";

    /// <summary>Whether the container is marked as holding configuration instances.</summary>
    /// <param name="container">The container.</param>
    /// <returns><see langword="true"/> when the container's configuration sets the mark.</returns>
    public static bool HoldsConfigurationInstances(this IStorageContainer container)
        => container.Metadata.TryGetValue(MetadataKey, out var mark) && mark is true;
}
