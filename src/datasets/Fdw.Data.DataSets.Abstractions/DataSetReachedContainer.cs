namespace Fdw.Data.DataSets.Abstractions;

/// <summary>A container of a data store that a run reads or writes through a data set (FDW-8269).</summary>
/// <param name="DataStore">The data store.</param>
/// <param name="Path">The path in the data store; empty when the data set states none, which the start of a run refuses as it refuses it for a container a pipeline names.</param>
/// <param name="Container">The container.</param>
public sealed record DataSetReachedContainer(string DataStore, string Path, string Container);
