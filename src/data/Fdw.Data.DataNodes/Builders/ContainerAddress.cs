namespace Fdw.Services.Data.Builders;

/// <summary>
/// Where a container sits in the store being built: its path and its name together (FDW-8880).
/// </summary>
/// <remarks>
/// Why both: the data makes a container name unique within a path (UX_DataContainer_DataPathId_Name_Current), not within a store, so two paths may each hold a
/// container named the same with fields and keys of their own. A name alone is never what identifies one.
/// </remarks>
/// <param name="Path">The name of the path that holds the container.</param>
/// <param name="Name">The name of the container.</param>
internal readonly record struct ContainerAddress(string Path, string Name);
