namespace Fdw.Services.Data.Abstractions;

/// <summary>A container a pipeline run writes, by name, as the pipeline states it (FDW-8482).</summary>
/// <param name="StoreName">The data store.</param>
/// <param name="PathName">The path; empty when the container is stated without one.</param>
/// <param name="ContainerName">The container; a table the path does not record is allowed.</param>
public sealed record DataStoreRunTarget(string StoreName, string PathName, string ContainerName);
