namespace Fdw.Services.Etl.Execution;

/// <summary>A data store container a pipeline touches directly, and whether it writes it (FDW-1161).</summary>
/// <param name="DataStore">The data store's name.</param>
/// <param name="Path">The path within the data store.</param>
/// <param name="Container">The container within the path.</param>
/// <param name="Writes">True when the pipeline writes the container; false when it reads it.</param>
public sealed record ReachedContainer(string DataStore, string Path, string Container, bool Writes)
{
    /// <summary>Gets a value indicating whether a maintenance step writes it (FDW-10373), which may do so in a store the host declares.</summary>
    public bool Maintains { get; init; }
}
