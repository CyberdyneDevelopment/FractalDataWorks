using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Services.Connections;
using Fdw.Results;
using Fdw.Services.Workspaces;

namespace Fdw.Services.Data;

/// <summary>
/// The owner of a path or a container of a shared data store (FDW-6967), and the one decision of whose scope a write of one is decided at.
/// </summary>
/// <remarks>
/// The store itself is the platform's and stays unowned; a workspace may own one path or one container of it, recorded as an <c>Owns</c> row of
/// <c>workspace.WorkspaceResource</c> like everything else a workspace owns. An owned item is decided at its owner's scope: its members, then the
/// platform administrator's recorded override (<c>datastores:override-owner</c>, FDW-7990), then the workspace's <c>MayWrite</c> together with the
/// setting for writes by non-members. An unowned one is decided by the store's rule as before: the <c>datastores:write</c> permission and the
/// cross-tenant check.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IDataStoreItemOwnership
{
    /// <summary>Reads who owns each path and container of one store.</summary>
    /// <param name="storeId">The data store's durable Id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The owners; a failure when they cannot be read, an item has two owners, or an owning workspace cannot be read.</returns>
    Task<Result<DataStoreItemOwners>> Owners(Guid storeId, CancellationToken cancellationToken = default);

    /// <summary>Decides whether the caller may change one path or container, at its owner's scope or, when it has none, the store's.</summary>
    /// <remarks>
    /// For an owned item, in this order: the owner of the workspace, or a member of it whose role writes, may; else a caller acting in the global
    /// tenant who holds <c>datastores:override-owner</c> may; else the workspace's <c>MayWrite</c> answers, and for a caller it admits the setting
    /// <c>DataStoreOwnerNonMemberWrite</c> in force for the owner's tenant allows the write, with or without a record, or refuses it. A permit that
    /// carries <see cref="DataStoreWritePermit.Recorded"/> is recorded by the caller of this method before it writes. A membership or a setting
    /// that cannot be read is a failure.
    /// </remarks>
    /// <param name="storeId">The data store's durable Id.</param>
    /// <param name="item">The item, for messages.</param>
    /// <param name="owner">The owner whose scope decides (<see cref="DataStoreItemOwners.Of(Fdw.Services.Connections.DataPathConfiguration, Fdw.Services.Connections.DataContainerConfiguration?)"/>); null when the item is the store's.</param>
    /// <param name="cancellationToken">Cancels the decision.</param>
    /// <returns>The permit when the caller may write it; the refusal, naming the owner or the store's permission, when not.</returns>
    Task<Result<DataStoreWritePermit>> MayWrite(Guid storeId, DataStoreItemAddress item, DataStoreItemOwner? owner, CancellationToken cancellationToken = default);

    /// <summary>Decides whether the caller, a pipeline run's identity, may write rows into one path or container (FDW-8482), at its owner's scope or the store's.</summary>
    /// <remarks>
    /// The order of <see cref="MayWrite"/> with one difference: the owning workspace's own rule is not asked, so a non-member who is no administrator of the
    /// workspace is decided by the setting <c>DataStoreOwnerNonMemberWrite</c> alone, which allows the write with or without a record, or refuses it. Whether
    /// the run's roles may write the store is the start's own check, made before this is asked.
    /// </remarks>
    /// <param name="storeId">The data store's durable Id.</param>
    /// <param name="item">The item, for messages.</param>
    /// <param name="owner">The owner whose scope decides; null when the item is the store's.</param>
    /// <param name="cancellationToken">Cancels the decision.</param>
    /// <returns>The permit when the run may write it; the refusal, naming the owner and the setting, when not.</returns>
    Task<Result<DataStoreWritePermit>> MayWriteAsRun(Guid storeId, DataStoreItemAddress item, DataStoreItemOwner? owner, CancellationToken cancellationToken = default);

    /// <summary>
    /// Decides whether the caller may give someone standing in a workspace that owns paths or containers (FDW-8121): add a member, raise a member's
    /// role, approve a request to join, or open joining without an approval.
    /// </summary>
    /// <remarks>
    /// The same order as <see cref="MayWrite"/>, asked after the workspace's own rule for the change: a member (the owner, or a membership that
    /// writes or manages members) may and is not recorded; else the platform administrator's override may and is recorded; else the setting
    /// <c>DataStoreOwnerNonMemberWrite</c> in force for the workspace's tenant allows it, with or without a record, or refuses it.
    /// </remarks>
    /// <param name="workspace">The workspace as stored, before the change: the caller's standing is read from it.</param>
    /// <param name="cancellationToken">Cancels the decision.</param>
    /// <returns>The permit; the refusal when the setting refuses; a failure when it cannot be decided.</returns>
    Task<Result<DataStoreStandingPermit>> MayGiveStanding(
        IWorkspaceImplementationConfiguration workspace, CancellationToken cancellationToken = default);

    /// <summary>
    /// Answers, for many paths and containers at once, who owns each and what the caller may do about its owner (FDW-8015). It asks the decision
    /// <see cref="MayWrite"/> makes, once for each scope among them, and writes and records nothing.
    /// </summary>
    /// <remarks>
    /// The reads are made in sets: their number depends on the tenants of the data stores among the items, never on how many items there are. The
    /// setting for writes by non-members is read once for each of those tenants, and only when an item's answer needs it.
    /// </remarks>
    /// <param name="items">The paths and containers.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>
    /// One answer for each item, in the order given. A caller with no right is answered false. A failure, with the result code
    /// <c>CallerRightsNotDecided</c>, when a read the decision needs fails, the setting's among them, or the setting states a value that is none
    /// of its choices; a canceled read is answered as canceled.
    /// </returns>
    Task<Result<IReadOnlyList<DataStoreItemStanding>>> Standings(
        IReadOnlyList<DataStoreItemReference> items, CancellationToken cancellationToken = default);

    /// <summary>Makes a workspace the owner of one path or container.</summary>
    /// <param name="item">The path or container.</param>
    /// <param name="workspaceName">The workspace to own it.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>The owner; a refusal when the item or workspace is not there, another workspace owns the item, the workspace is of another tenant,
    /// or the caller may not change the item or the workspace; a failure when a write past an owner cannot be recorded.</returns>
    Task<Result<DataStoreItemOwner>> Assign(DataStoreItemAddress item, string workspaceName, CancellationToken cancellationToken = default);

    /// <summary>Gives one path or container back to its store.</summary>
    /// <param name="item">The path or container.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success; a refusal when the item is not there, has no owner of its own, or the caller may not change it at its owner's scope or by
    /// the override; a failure when a write past an owner cannot be recorded.</returns>
    Task<Result> Release(DataStoreItemAddress item, CancellationToken cancellationToken = default);

    /// <summary>Records, as <see cref="Assign"/> does before it writes, that the caller lends an item to a workspace past its owner's scope (FDW-8983).</summary>
    /// <remarks>
    /// For a write that is not an <see cref="Assign"/> but gives the item to a workspace as one does, such as a promotion, which writes the owning link in a unit of its
    /// own. A permit that records nothing records nothing here. The record is written first, so a lend past an owner is never unrecorded; it is not taken back if the unit
    /// that follows fails, because the promotion's unit is not this method's to settle.
    /// </remarks>
    /// <param name="storeId">The data store's durable Id.</param>
    /// <param name="item">The path or container by name.</param>
    /// <param name="path">The path, or the path the container sits in.</param>
    /// <param name="container">The container; null when the item is the path.</param>
    /// <param name="workspace">The workspace the item is lent to.</param>
    /// <param name="permit">What allowed the change of the item, from <see cref="MayWrite"/>.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Success, also when nothing needed recording; a failure when the record cannot be written.</returns>
    Task<Result> RecordLend(
        Guid storeId, DataStoreItemAddress item, DataPathConfiguration path, DataContainerConfiguration? container,
        IWorkspaceImplementationConfiguration workspace, DataStoreWritePermit permit, CancellationToken cancellationToken = default);
}
