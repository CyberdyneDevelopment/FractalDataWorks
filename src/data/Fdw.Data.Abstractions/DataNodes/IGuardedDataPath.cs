using System.Collections.Generic;

namespace Fdw.Data.Abstractions;

/// <summary>
/// A data path that says who may read its containers: what its configuration states of them, for the data gateway to check before a read.
/// </summary>
/// <remarks>
/// The path holds this and not the container, because every store builder makes containers of its own and all of them hang them under the paths the
/// shared base builds. A container whose path is not one of these (a detached one, reached by its physical address) has no configuration to state anything.
/// </remarks>
public interface IGuardedDataPath : IDataNodePath
{
    /// <summary>Gets the policies the path states, every one of which has to admit a caller.</summary>
    IReadOnlyList<DataPathPolicy> Policies { get; }

    /// <summary>Gets the permission a container of the path asks its readers to hold.</summary>
    /// <param name="containerName">The container.</param>
    /// <returns>The permission, or <see langword="null"/> when the container states none.</returns>
    string? RequiredPermission(string containerName);
}
