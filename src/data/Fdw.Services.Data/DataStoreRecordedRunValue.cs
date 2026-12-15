using System;
using System.Collections.Generic;
using System.Text.Json;

namespace Fdw.Services.Data;

/// <summary>The record of a run admitted to write an owned path or container (FDW-8482): the item, its owner, the pipeline and the run's roles.</summary>
/// <param name="StoreId">The data store's durable Id.</param>
/// <param name="Store">The data store's name.</param>
/// <param name="Path">The path's name.</param>
/// <param name="Container">The container the run writes; null when the path itself is stated.</param>
/// <param name="WorkspaceId">The owning workspace's durable Id.</param>
/// <param name="Workspace">The owning workspace's name.</param>
/// <param name="OrganizationId">The organization the owning workspace belongs to.</param>
/// <param name="ThroughPath">Whether the container is owned through its path.</param>
/// <param name="Pipeline">The pipeline the run is of.</param>
/// <param name="RunRoles">The roles the run acts with.</param>
internal sealed record DataStoreRecordedRunValue(
    Guid StoreId,
    string Store,
    string Path,
    string? Container,
    Guid WorkspaceId,
    string Workspace,
    Guid OrganizationId,
    bool ThroughPath,
    string Pipeline,
    IReadOnlyList<string> RunRoles)
{
    /// <summary>The value for a run admitted to write an item.</summary>
    /// <param name="item">The item and its owner.</param>
    /// <param name="pipelineName">The pipeline the run is of.</param>
    /// <param name="runRoles">The roles the run acts with.</param>
    /// <returns>The value as the text the record keeps.</returns>
    internal static string Of(DataStoreRunItem item, string pipelineName, IReadOnlyList<string> runRoles) =>
        JsonSerializer.Serialize(new DataStoreRecordedRunValue(
            item.StoreId, item.Address.StoreName, item.Address.PathName, item.Address.ContainerName, item.Owner.WorkspaceId,
            item.Owner.WorkspaceName, item.Owner.OrganizationId, item.Owner.ThroughPath, pipelineName, runRoles));
}
