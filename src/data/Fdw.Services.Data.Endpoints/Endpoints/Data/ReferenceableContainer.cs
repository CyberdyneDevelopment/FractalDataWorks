using Fdw.Data.Abstractions;
using Fdw.Services.Connections;

namespace Fdw.Services.Data.Endpoints;

/// <summary>A container a Foreign key being created may reference, with the path that holds it (FDW-8880): two paths may each hold a container of one name.</summary>
/// <param name="Path">The name of the path that holds the container.</param>
/// <param name="Container">The container, with its keys built.</param>
public sealed record ReferenceableContainer(string Path, DataContainerConfiguration Container);
