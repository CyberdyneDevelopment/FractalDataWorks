using Fdw.Services.Connections;

namespace Fdw.Services.Data;

/// <summary>One path, or one container of it, that a write of a data store adds, changes or removes (FDW-6968).</summary>
/// <param name="Path">The path: as written when the write keeps it, as stored when the write removes it.</param>
/// <param name="Container">The container; null when the change is to the path itself.</param>
/// <param name="StoredDefinition">The item's definition as stored, as JSON (a path without its containers); null when the write adds it.</param>
/// <param name="WrittenDefinition">The item's definition as written, as JSON (a path without its containers); null when the write removes it.</param>
public sealed record DataStoreItemChange(DataPathConfiguration Path, DataContainerConfiguration? Container, string? StoredDefinition, string? WrittenDefinition);
