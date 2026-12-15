using System;
using System.Collections.Generic;
using Fdw.Operations.Abstractions.Audit;
using Fdw.Services.Connections;
using Fdw.Services.Workspaces;

namespace Fdw.Services.Data;

/// <summary>
/// One change by someone who is no member of an owner, as it is recorded (FDW-7990): a write of one path or container, or standing given in a
/// workspace that owns some (FDW-8121).
/// </summary>
/// <param name="UserId">The caller who makes it.</param>
/// <param name="ChangeKind">The change kind the audit records.</param>
/// <param name="Level">The administrative level it is filed at.</param>
/// <param name="ItemKind">What was changed: a path's or container's workspace resource kind, or the workspace.</param>
/// <param name="ItemId">Its durable Id.</param>
/// <param name="Subject">What was changed and whose it is, for the log.</param>
/// <param name="OldValue">The item before the change; null when the change adds it, or gives standing.</param>
/// <param name="NewValue">The item after the change; null when the change removes it or releases its owner.</param>
internal sealed record DataStoreRecordedWrite(
    string UserId,
    string ChangeKind,
    IAdministrativeLevel Level,
    string ItemKind,
    Guid ItemId,
    string Subject,
    string? OldValue,
    string? NewValue)
{
    // The item kind a record of standing given states.
    private const string WorkspaceItemKind = "Workspace";

    /// <summary>A path or container that a save or a delete of its store adds, changes or removes.</summary>
    /// <param name="userId">The caller who writes.</param>
    /// <param name="bypass">The owner the caller is no member of, and what allowed the caller.</param>
    /// <param name="storeId">The data store's durable Id.</param>
    /// <param name="item">The path or container by name.</param>
    /// <param name="change">What the write touches.</param>
    /// <returns>The write to record.</returns>
    internal static DataStoreRecordedWrite OfChange(
        string userId, DataStoreOwnerBypass bypass, Guid storeId, DataStoreItemAddress item, DataStoreItemChange change) =>
        OfItem(userId,
            bypass,
            ActionOf(change),
            new DataStoreItemTarget(change.Path, change.Container),
            item,
            change.StoredDefinition is null ? null : DataStoreRecordedWriteValue.Of(storeId, item, bypass.Owner, change.StoredDefinition),
            change.WrittenDefinition is null ? null : DataStoreRecordedWriteValue.Of(storeId, item, bypass.Owner, change.WrittenDefinition));

    /// <summary>A container under an owned path that is given an owner of its own.</summary>
    /// <param name="userId">The caller who writes.</param>
    /// <param name="bypass">The path's owner, whom the caller is no member of, and what allowed the caller.</param>
    /// <param name="storeId">The data store's durable Id.</param>
    /// <param name="item">The path or container by name.</param>
    /// <param name="target">The path and container.</param>
    /// <param name="workspace">The workspace the item is given to.</param>
    /// <returns>The write to record.</returns>
    internal static DataStoreRecordedWrite OfAssign(
        string userId, DataStoreOwnerBypass bypass, Guid storeId, DataStoreItemAddress item, DataStoreItemTarget target,
        IWorkspaceImplementationConfiguration workspace) =>
        OfItem(userId,
            bypass,
            DataStoreRecordedActions.Assign,
            target,
            item,
            DataStoreRecordedWriteValue.Of(storeId, item, bypass.Owner, null),
            DataStoreRecordedWriteValue.Of(storeId, item, workspace));

    /// <summary>A path or container that is given back to its store.</summary>
    /// <param name="userId">The caller who writes.</param>
    /// <param name="bypass">The owner that is released, whom the caller is no member of, and what allowed the caller.</param>
    /// <param name="storeId">The data store's durable Id.</param>
    /// <param name="item">The path or container by name.</param>
    /// <param name="target">The path and container.</param>
    /// <returns>The write to record.</returns>
    internal static DataStoreRecordedWrite OfRelease(
        string userId, DataStoreOwnerBypass bypass, Guid storeId, DataStoreItemAddress item, DataStoreItemTarget target) =>
        OfItem(userId,
            bypass,
            DataStoreRecordedActions.Release,
            target,
            item,
            DataStoreRecordedWriteValue.Of(storeId, item, bypass.Owner, null),
            null);

    /// <summary>Standing given in a workspace that owns paths or containers, by someone who is no member of it (FDW-8121).</summary>
    /// <param name="userId">The caller who gives it.</param>
    /// <param name="type">What allowed the caller.</param>
    /// <param name="workspace">The workspace.</param>
    /// <param name="grant">What is given, and to whom.</param>
    /// <returns>The change to record.</returns>
    internal static DataStoreRecordedWrite OfStanding(
        string userId, IDataStoreOwnerBypassType type, IWorkspaceImplementationConfiguration workspace, WorkspaceStandingGrant grant) =>
        new(userId,
            string.Concat(type.StandingKindPrefix, grant.Kind),
            type.Level,
            WorkspaceItemKind,
            workspace.Id,
            string.Concat("standing in workspace '", workspace.Name, "'"),
            null,
            DataStoreRecordedStandingValue.Of(workspace, grant));

    /// <summary>A pipeline run admitted to write a path or a container, by an identity that is no member of its owner (FDW-8482).</summary>
    /// <param name="userId">The identity the run acts as.</param>
    /// <param name="bypass">The owner it is no member of, and what allowed it.</param>
    /// <param name="item">The item and its owner.</param>
    /// <param name="pipelineName">The pipeline the run is of.</param>
    /// <param name="runRoles">The roles the run acts with.</param>
    /// <returns>The admission to record: it states that the run may write the item, not that it wrote.</returns>
    internal static DataStoreRecordedWrite OfRun(
        string userId, DataStoreOwnerBypass bypass, DataStoreRunItem item, string pipelineName, IReadOnlyList<string> runRoles) =>
        OfItem(userId,
            bypass,
            DataStoreRecordedActions.Run,
            item.Target,
            item.Address,
            null,
            DataStoreRecordedRunValue.Of(item, pipelineName, runRoles));

    private static DataStoreRecordedWrite OfItem(
        string userId, DataStoreOwnerBypass bypass, string action, DataStoreItemTarget target, DataStoreItemAddress item, string? oldValue, string? newValue) =>
        new(userId,
            string.Concat(bypass.Type.ChangeKindPrefix, action),
            bypass.Type.Level,
            KindOfItem(target.Container),
            IdOfItem(target.Path, target.Container),
            string.Concat("'", item.ToString(), "' owned by workspace '", bypass.Owner.WorkspaceName, "'"),
            oldValue,
            newValue);

    private static string ActionOf(DataStoreItemChange change)
    {
        if (change.StoredDefinition is null) return DataStoreRecordedActions.Add;

        return change.WrittenDefinition is null ? DataStoreRecordedActions.Delete : DataStoreRecordedActions.Change;
    }

    private static string KindOfItem(DataContainerConfiguration? container) =>
        container is null ? DataPathResourceKind.KindName : DataContainerResourceKind.KindName;

    private static Guid IdOfItem(DataPathConfiguration path, DataContainerConfiguration? container) =>
        container is null ? path.Id : container.Id;
}
