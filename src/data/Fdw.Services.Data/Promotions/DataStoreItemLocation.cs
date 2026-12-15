using Fdw.Services.Connections;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Promotions;

namespace Fdw.Services.Data.Promotions;

/// <summary>Where a path or a container of a shared data store is: the store, the path, and the container when the item is one (FDW-8983).</summary>
/// <param name="Store">The data store, read whole.</param>
/// <param name="Path">The path; the item itself, or the one the container sits in.</param>
/// <param name="Container">The container; null when the item is the path.</param>
internal sealed record DataStoreItemLocation(IDataStoreImplementationConfiguration Store, DataPathConfiguration Path, DataContainerConfiguration? Container)
{
    /// <summary>Gets the address by names, as the item ownership asks about an item.</summary>
    internal DataStoreItemAddress Address => new(Store.Name, Path.Name, Container?.Name);

    /// <summary>States what a path reaches: the store it belongs to. Handed to the mover of the kind <c>DataPath</c> when it is registered.</summary>
    /// <param name="location">Where the path is.</param>
    /// <returns>The store, by its Id.</returns>
    internal static PromotionDependency ReachedByPath(DataStoreItemLocation location) =>
        new(WorkspaceResourceKinds.ByName(DataStoreResourceKind.KindName), location.Store.Id, location.Store.Name);

    /// <summary>States what a container reaches: the path it sits in. Handed to the mover of the kind <c>DataContainer</c> when it is registered.</summary>
    /// <param name="location">Where the container is.</param>
    /// <returns>The path, by its Id.</returns>
    internal static PromotionDependency ReachedByContainer(DataStoreItemLocation location) =>
        new(WorkspaceResourceKinds.ByName(DataPathResourceKind.KindName), location.Path.Id, location.Path.Name);
}
