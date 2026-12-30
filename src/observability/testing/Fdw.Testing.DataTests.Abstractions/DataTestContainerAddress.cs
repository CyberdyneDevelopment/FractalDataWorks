namespace Fdw.Testing.DataTests.Abstractions;

/// <summary>Where a container is: its data store, the path in it, and its name, written <c>store/path/container</c> in a step.</summary>
public sealed class DataTestContainerAddress
{
    /// <summary>What stands between the parts of an address in a step.</summary>
    public const char Separator = '/';

    /// <summary>Initializes a new instance of the <see cref="DataTestContainerAddress"/> class.</summary>
    /// <param name="dataStore">The data store's name.</param>
    /// <param name="path">The path's name.</param>
    /// <param name="container">The container's name.</param>
    public DataTestContainerAddress(string dataStore, string path, string container)
    {
        DataStore = dataStore;
        Path = path;
        Container = container;
    }

    /// <summary>Gets the data store's name.</summary>
    public string DataStore { get; }

    /// <summary>Gets the path's name.</summary>
    public string Path { get; }

    /// <summary>Gets the container's name.</summary>
    public string Container { get; }

    /// <summary>Gets the address as a step writes it.</summary>
    /// <returns>The three names with a slash between them.</returns>
    public override string ToString() => string.Concat(DataStore, "/", Path, "/", Container);
}
