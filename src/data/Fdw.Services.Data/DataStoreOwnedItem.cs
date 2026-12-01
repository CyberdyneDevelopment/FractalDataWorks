using Fdw.Services.Connections;
using Fdw.Services.Workspaces;

namespace Fdw.Services.Data;

/// <summary>A path or a container a workspace is about to release, found in its data store (FDW-8121).</summary>
/// <param name="Store">The data store.</param>
/// <param name="Target">The path and, for a container, the container.</param>
/// <param name="Row">The workspace's owner row.</param>
internal sealed record DataStoreOwnedItem(IDataStoreImplementationConfiguration Store, DataStoreItemTarget Target, WorkspaceResourceConfiguration Row)
{
    /// <summary>Gets the item by name.</summary>
    internal DataStoreItemAddress Address => new(Store.Name, Target.Path.Name, Target.Container?.Name);
}
