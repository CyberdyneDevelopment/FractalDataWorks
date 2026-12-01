using Fdw.Services.Connections;

namespace Fdw.Services.Data;

/// <summary>The records of a path of a data store, or of one container of it, that a change of ownership is about (FDW-7990).</summary>
/// <param name="Path">The path.</param>
/// <param name="Container">The container; null for the path itself.</param>
internal sealed record DataStoreItemTarget(DataPathConfiguration Path, DataContainerConfiguration? Container);
