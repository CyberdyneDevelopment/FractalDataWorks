using System;
using System.Text.Json;
using System.Text.Json.Nodes;
using Fdw.Services.Workspaces;

namespace Fdw.Services.Data;

/// <summary>
/// One side of the record of a write by a non-member of the owner, the old value or the new one (FDW-7990): which store, path and container, which workspace owns it
/// on that side, and the item's definition there.
/// </summary>
/// <param name="StoreId">The data store's durable Id.</param>
/// <param name="Store">The data store's name.</param>
/// <param name="Path">The path's name.</param>
/// <param name="Container">The container's name; null for the path itself.</param>
/// <param name="WorkspaceId">The owning workspace's durable Id.</param>
/// <param name="Workspace">The owning workspace's name.</param>
/// <param name="OrganizationId">The organization the owning workspace belongs to.</param>
/// <param name="ThroughPath">True when a container is owned through the path it is under.</param>
/// <param name="Definition">The item's definition; null when the change is to who owns it and not to what it is.</param>
internal sealed record DataStoreRecordedWriteValue(
    Guid StoreId,
    string Store,
    string Path,
    string? Container,
    Guid WorkspaceId,
    string Workspace,
    Guid OrganizationId,
    bool ThroughPath,
    JsonNode? Definition)
{
    /// <summary>The value for an item as its owner holds it.</summary>
    /// <param name="storeId">The data store's durable Id.</param>
    /// <param name="item">The path or container.</param>
    /// <param name="owner">The owning workspace on this side.</param>
    /// <param name="definition">The item's definition as JSON; null when only the ownership changes.</param>
    /// <returns>The value as the text the record keeps.</returns>
    internal static string Of(Guid storeId, DataStoreItemAddress item, DataStoreItemOwner owner, string? definition) =>
        JsonSerializer.Serialize(new DataStoreRecordedWriteValue(
            storeId, item.StoreName, item.PathName, item.ContainerName, owner.WorkspaceId, owner.WorkspaceName, owner.OrganizationId,
            owner.ThroughPath, definition is null ? null : JsonNode.Parse(definition)));

    /// <summary>The value for an item a workspace is about to own in its own right.</summary>
    /// <param name="storeId">The data store's durable Id.</param>
    /// <param name="item">The path or container.</param>
    /// <param name="workspace">The workspace that is to own it.</param>
    /// <returns>The value as the text the record keeps.</returns>
    internal static string Of(Guid storeId, DataStoreItemAddress item, IWorkspaceImplementationConfiguration workspace) =>
        JsonSerializer.Serialize(new DataStoreRecordedWriteValue(
            storeId, item.StoreName, item.PathName, item.ContainerName, workspace.Id, workspace.Name, workspace.OrganizationId,
            ThroughPath: false, Definition: null));
}
