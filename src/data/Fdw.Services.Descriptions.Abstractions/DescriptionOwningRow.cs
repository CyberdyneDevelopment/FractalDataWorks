namespace Fdw.Services.Descriptions.Abstractions;

/// <summary>
/// Where the row of a described thing is kept, for the types whose system-owned things a platform administrator may describe (FDW-8411): the row whose tenant
/// says whether the thing is the system tenant's. Only that row's id and tenant are read.
/// </summary>
/// <param name="Path">The path (schema) of the thing's domain table.</param>
/// <param name="Container">The thing's domain table.</param>
public sealed record DescriptionOwningRow(string Path, string Container);
