using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using Fdw.Services.Workspaces.Abstractions;

namespace Fdw.Services.Workspaces;

/// <summary>
/// Decides whether the calling user may view, change, or query a particular workspace, or find it to ask to join.
/// </summary>
/// <remarks>
/// <c>workspaces:write</c> answers "may this caller have workspaces at all". It does not answer
/// "which ones", and until this existed nothing did: the row-level policy filters on tenant and
/// visibility group, the endpoints never read <c>OwnerUserId</c> or <c>WorkspaceMember</c>, and the
/// member roles were a vocabulary no authorization path consulted. Anyone holding the
/// permission could edit or delete every workspace in the tenant.
/// <para>
/// One decision, in one place, because the next workspace-scoped write — a note, a resource, a
/// relationship — asks the same question, and a rule re-derived per endpoint is a rule that will
/// eventually differ per endpoint.
/// </para>
/// <para>
/// Every answer is additive (FDW-936): the platform permission OR standing in the workspace
/// (ownership, a membership whose role answers the question, and for seeing and viewing its
/// visibility). A refusal of seeing, viewing or changing answers 404 when the caller cannot see the
/// workspace at all and 403 once they can, so a refusal never confirms a name the caller could not
/// otherwise find.
/// </para>
/// </remarks>
public interface IWorkspaceAccessPolicy
{
    /// <summary>Whether the calling user may find <paramref name="workspace"/> to ask to join it.</summary>
    /// <param name="workspace">The workspace, with its members loaded.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success when the caller may ask to join it; a 404-category failure when they may not.</returns>
    /// <remarks>
    /// Anyone who may view it, any in-effect membership, or a visibility that lists it (Discoverable,
    /// Open). Only the membership request asks this. Listings ask <see cref="MayView"/>: a workspace
    /// is listed for exactly the callers who have it (FDW-937).
    /// </remarks>
    Task<IGenericResult> MaySee(IWorkspaceImplementationConfiguration workspace, CancellationToken cancellationToken = default);

    /// <summary>Whether the calling user may view <paramref name="workspace"/>: its page, map, readiness, members, notes and data views.</summary>
    /// <param name="workspace">The workspace, with its members loaded.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success when the caller may view it; a failure carrying the reason when they may not.</returns>
    /// <remarks>
    /// Owner, a membership with any role of the workspace,
    /// <c>workspaces:read</c> or <c>workspaces:query</c>, <c>workspaces/{id}:view</c> or <c>:query</c>,
    /// or a visibility that grants view
    /// (Open). Viewing never includes the rows of the data sets attached to it -- that is <see cref="MayReadItems"/>.
    /// </remarks>
    Task<IGenericResult> MayView(IWorkspaceImplementationConfiguration workspace, CancellationToken cancellationToken = default);

    /// <summary>Whether the calling user may change <paramref name="workspace"/>.</summary>
    /// <param name="workspace">The workspace, with its members loaded.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// Success when the caller may write it; a failure carrying the reason when they may not.
    /// A result rather than a bool, so a refusal reaches the caller as the refusal it is instead of
    /// as a value somebody has to remember to turn back into one.
    /// </returns>
    Task<IGenericResult> MayWrite(IWorkspaceImplementationConfiguration workspace, CancellationToken cancellationToken = default);

    /// <summary>Whether the calling user may change the workspace's items of a type as one of its own: its owner, or a member whose role changes them.</summary>
    /// <param name="workspace">The workspace, with its members and roles loaded.</param>
    /// <param name="itemType">The item type's name.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// True or false; a <c>WorkspaceAccessUndetermined</c> failure when the caller's roles cannot be read, so an unknown membership is never
    /// answered as no membership.
    /// </returns>
    /// <remarks>
    /// <c>workspaces:write</c> does not count: <see cref="MayManageItems"/> is the question that admits it. This one is for a decision that treats a
    /// member differently from anyone else who may change the items, such as recording a platform administrator's override of an owner
    /// (FDW-7990). A caller who is not a member is not refused or logged as refused: the answer is false.
    /// </remarks>
    Task<IGenericResult<bool>> ManagesAsMember(IWorkspaceImplementationConfiguration workspace, string itemType, CancellationToken cancellationToken = default);

    /// <summary>Whether the caller has a member's say over the workspace's items of a type: its owner, or a membership whose role changes them or manages members.</summary>
    /// <param name="workspace">The workspace, as stored.</param>
    /// <param name="itemType">The item type's name.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>
    /// Whether they have (FDW-8121); a platform or tenant permission does not count. A failure when the caller's standing cannot be worked out.
    /// </returns>
    Task<IGenericResult<bool>> StandsAsMember(IWorkspaceImplementationConfiguration workspace, string itemType, CancellationToken cancellationToken = default);

    /// <summary>
    /// Answers <see cref="ManagesAsMember"/> and <see cref="MayManageItems"/> for several workspaces at once, reading the caller's roles once (FDW-8015).
    /// </summary>
    /// <param name="workspaces">The workspaces, with their members and roles loaded.</param>
    /// <param name="itemType">The item type's name.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// Each workspace's answers by its Id; a <c>WorkspaceAccessUndetermined</c> failure when the caller's roles cannot be read. A workspace whose items the
    /// caller may not change is answered false and is not logged as a refusal: nothing was asked to be done.
    /// </returns>
    Task<IGenericResult<IReadOnlyDictionary<Guid, WorkspaceItemStanding>>> ManageStandings(
        IReadOnlyList<IWorkspaceImplementationConfiguration> workspaces, string itemType, CancellationToken cancellationToken = default);

    /// <summary>Whether the calling user sees which items of a type <paramref name="workspace"/> holds.</summary>
    /// <param name="workspace">The workspace, with its members and roles loaded.</param>
    /// <param name="itemType">The item type's name.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success when they do; a failure carrying the reason when they may not.</returns>
    /// <remarks>The owner and a member whose role lists them; for a type that is not for members only, also whoever may view the workspace by a permission or because it is open.</remarks>
    Task<IGenericResult> MayViewItems(IWorkspaceImplementationConfiguration workspace, string itemType, CancellationToken cancellationToken = default);

    /// <summary>Whether the calling user may read what the items of a type in <paramref name="workspace"/> hold: the rows of its data sets, the files of its documents.</summary>
    /// <param name="workspace">The workspace, with its members and roles loaded.</param>
    /// <param name="itemType">The item type's name.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success when the caller may read them; a failure carrying the reason when they may not.</returns>
    /// <remarks>
    /// The owner, a member whose membership is in effect and whose role reads them, or a holder of
    /// <c>workspaces:query</c> (FDW-936). Visibility never grants rows. A third party's API key rides
    /// on membership (FDW-876): a principal holding no platform permission reaches exactly the
    /// workspaces it is a member of, Open or not.
    /// </remarks>
    Task<IGenericResult> MayReadItems(IWorkspaceImplementationConfiguration workspace, string itemType, CancellationToken cancellationToken = default);

    /// <summary>Whether the calling user may put an item of a type in <paramref name="workspace"/>.</summary>
    /// <param name="workspace">The workspace, with its members and roles loaded.</param>
    /// <param name="itemType">The item type's name.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success when the caller may; a failure carrying the reason when they may not. Whether the workspace holds items of the type is asked separately.</returns>
    Task<IGenericResult> MayAddItems(IWorkspaceImplementationConfiguration workspace, string itemType, CancellationToken cancellationToken = default);

    /// <summary>Whether the calling user may change an item of a type in <paramref name="workspace"/>, or take one out of it.</summary>
    /// <param name="workspace">The workspace, with its members and roles loaded.</param>
    /// <param name="itemType">The item type's name.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success when the caller may; a failure carrying the reason when they may not.</returns>
    Task<IGenericResult> MayManageItems(IWorkspaceImplementationConfiguration workspace, string itemType, CancellationToken cancellationToken = default);

    /// <summary>Works out what the calling user may do with the items of <paramref name="workspace"/>, for an answer that lists items of several types.</summary>
    /// <param name="workspace">The workspace, with its members and roles loaded.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The access; the refusal of <see cref="MayView"/> when the caller may not view the workspace at all.</returns>
    Task<IGenericResult<WorkspaceItemAccess>> ItemAccess(IWorkspaceImplementationConfiguration workspace, CancellationToken cancellationToken = default);

    /// <summary>Works out what the calling user may do with the items of one type in <paramref name="workspace"/>, for an answer that lists them.</summary>
    /// <param name="workspace">The workspace, with its members and roles loaded.</param>
    /// <param name="itemType">The item type's name.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The rights; the refusal of <see cref="MayViewItems"/> when the caller may not see the items.</returns>
    Task<IGenericResult<WorkspaceItemRights>> ItemRights(IWorkspaceImplementationConfiguration workspace, string itemType, CancellationToken cancellationToken = default);

    /// <summary>Whether the calling user decides which roles <paramref name="workspace"/> has, what each may do and what types of item it holds.</summary>
    /// <param name="workspace">The workspace, with its members and roles loaded.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success for the owner, a Steward and a holder of <c>workspaces:members</c>; a failure carrying the reason otherwise.</returns>
    Task<IGenericResult> MayManageRoles(IWorkspaceImplementationConfiguration workspace, CancellationToken cancellationToken = default);

    /// <summary>Whether the calling user may decide who is in <paramref name="workspace"/>: list, approve and deny requests to join.</summary>
    /// <param name="workspace">The workspace, with its members loaded.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success when the caller manages its members; a failure carrying the reason when they may not.</returns>
    /// <remarks>
    /// The owner, a member whose role manages members (Owner, Steward), or a holder of
    /// <c>workspaces:members</c> (FDW-1071). <c>workspaces:write</c> does not answer it: changing a
    /// workspace is not deciding who belongs to it.
    /// </remarks>
    Task<IGenericResult> MayManageMembers(IWorkspaceImplementationConfiguration workspace, CancellationToken cancellationToken = default);

    /// <summary>Whether the calling user may grant, change or remove a membership holding <paramref name="role"/>.</summary>
    /// <param name="workspace">The workspace, with its members loaded.</param>
    /// <param name="role">The role being granted, or the role the member holds now.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success when the caller manages members and stands at or above the role; a failure carrying the reason otherwise.</returns>
    /// <remarks>
    /// <see cref="MayManageMembers"/>, then rank: a member grants and changes only roles at or below their
    /// own, so a Steward cannot make an Owner or remove one (FDW-1071). The owner and holders of
    /// <c>workspaces:members</c> handle every role. An unknown role (the NotFound option) has rank 0.
    /// </remarks>
    Task<IGenericResult> MayManageRole(
        IWorkspaceImplementationConfiguration workspace, IWorkspaceRole role, CancellationToken cancellationToken = default);

    /// <summary>Whether the calling user may attach the data set <paramref name="dataSetId"/> to <paramref name="workspace"/>.</summary>
    /// <param name="workspace">The workspace, with its members loaded.</param>
    /// <param name="dataSetId">The data set to attach.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success when the caller may attach it; a failure carrying the reason when they may not.</returns>
    /// <remarks>
    /// The one decision for granting a data set through a workspace (FDW-937). A workspace serves its
    /// data sets past row-level security, so attaching one is granting its rows to every member. It
    /// takes all three: the caller may add data sets to the workspace (<see cref="MayAddItems"/>); the data set
    /// resolves as the caller, so row-level security lets them see it (a 404 when it does not); and
    /// the caller holds a grant for it -- <c>datasets:grant</c> for their tenant,
    /// <c>datasets/{id}:grant</c> for the one set, <c>datasets:*</c> or <c>*:*</c>.
    /// </remarks>
    Task<IGenericResult> MayAttachDataSet(
        IWorkspaceImplementationConfiguration workspace, Guid dataSetId, CancellationToken cancellationToken = default);
}
