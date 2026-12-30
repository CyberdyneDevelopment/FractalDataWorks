using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Data.Abstractions;
using Fdw.Results;

namespace Fdw.Services.Configuration;

/// <summary>
/// Puts a newly made member somewhere, in the unit of work that makes it (FDW-3692).
/// </summary>
/// <remarks>
/// The service base cannot name where a member goes: that is the business of a domain above it (the workspaces domain places a data set
/// in its owner's default workspace). So the base asks, through this, at the one point every member is made, and the domain answers. The
/// placement runs inside the same unit as the member's own rows, so a placement that fails takes the member with it and nothing is
/// ever made unplaced. A placement that cannot place says why with a failed result; it never places the member somewhere it guessed.
/// Its pair is <see cref="Unplace"/>, which the base calls in the unit that deletes the member (FDW-8470).
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IConfigurationPlacement
{
    /// <summary>Places a member that was just made in <paramref name="unit"/>.</summary>
    /// <param name="request">What was made.</param>
    /// <param name="unit">The unit of work the member was made in; the placement writes into it.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success, or the failure that stops the member being made.</returns>
    Task<Result> Place(PlacementRequest request, ConfigurationWriteScope unit, CancellationToken cancellationToken = default);

    /// <summary>Takes away every placement of a member that is being deleted in <paramref name="unit"/> (FDW-8470).</summary>
    /// <param name="request">What is being deleted.</param>
    /// <param name="unit">The unit of work that deletes the member; the unplacement writes into it.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success (also when the member had no placement), or the failure that stops the member being deleted.</returns>
    /// <remarks>
    /// What <see cref="Place"/> wrote in the unit that made the member, this takes away in the unit that deletes it, so a deleted member leaves
    /// nothing that still names it. It does not depend on whether members are placed now: a member placed while that was on is unplaced when it is off.
    /// </remarks>
    Task<Result> Unplace(PlacementRequest request, ConfigurationWriteScope unit, CancellationToken cancellationToken = default);

    /// <summary>Makes a member live in the workspace its write states as its owner, in <paramref name="unit"/> (FDW-8785).</summary>
    /// <param name="request">The member whose owner is a workspace.</param>
    /// <param name="workspaceId">The workspace that owns the member.</param>
    /// <param name="unit">The unit of work that writes the member; the change is written into it, so the member and its ownership land together or not at all.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success, or the failure that stops the member being written.</returns>
    /// <remarks>
    /// Asked on every write of a member whose owner is a workspace, so it changes nothing when the member already has exactly one owning link and that link is under
    /// <paramref name="workspaceId"/>. Otherwise its current owning links are retired and one is written under that workspace. A link that only attaches the member (another
    /// relationship) is left. A member whose owner is not a workspace is not asked: a user's or an organization's data set lives where it was placed, and <see cref="Disown"/>
    /// is asked when a workspace owned it before. A placement with no workspaces to write refuses.
    /// </remarks>
    Task<Result> Reown(PlacementRequest request, Guid workspaceId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default);

    /// <summary>Ends the ownership of a member by a workspace, in <paramref name="unit"/>, when its write states an owner that is not a workspace (FDW-11068).</summary>
    /// <param name="request">The member whose owner changes.</param>
    /// <param name="workspaceId">The workspace that owned the member.</param>
    /// <param name="unit">The unit of work that writes the member; the change is written into it, so the new owner and the end of the old ownership land together or not at all.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success (also when the workspace has no owning link to the member), or the failure that stops the member being written.</returns>
    /// <remarks>
    /// Only the owning links under <paramref name="workspaceId"/> are retired. An owning link under another workspace, and a link of another relationship, stay. The member is
    /// placed nowhere else: a default workspace would let its members read what they could not read before.
    /// </remarks>
    Task<Result> Disown(PlacementRequest request, Guid workspaceId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default);

    /// <summary>Reads and judges the place a write states for the member it is about to make (<see cref="StatedPlacement"/>, FDW-9475), before any unit of work is open.</summary>
    /// <param name="request">What is about to be made.</param>
    /// <param name="place">The place the write stated, as its caller named it.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The workspace the member will be placed in, or the refusal that stops the member being made.</returns>
    /// <remarks>
    /// Asked by the write that opens its own unit, before it opens it (as <see cref="IConfigurationWritePreparer{T}"/> is): the read of the place and of who may add to it uses
    /// connections of its own, and a read on another connection while the unit holds locks on rows it wrote waits for the unit, which waits for the read. A stated place that is
    /// not there, that the caller may not add to or that cannot hold the member refuses the member with a code that says so; it never places the member where an unstated one would go.
    /// </remarks>
    Task<Result<Guid>> ResolvePlace(PlacementRequest request, string place, CancellationToken cancellationToken = default);

    /// <summary>Places a member that was just made in the workspace <see cref="ResolvePlace"/> answered for its write, in <paramref name="unit"/>.</summary>
    /// <param name="request">What was made.</param>
    /// <param name="workspaceId">The workspace <see cref="ResolvePlace"/> answered.</param>
    /// <param name="unit">The unit of work the member was made in; the placement reads and writes only through it, so the member and its place land together or not at all.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>Success, or the failure that stops the member being made.</returns>
    /// <remarks>Asked instead of <see cref="Place"/>, never after it: the place a member with no statement goes is not written.</remarks>
    Task<Result> PlaceIn(PlacementRequest request, Guid workspaceId, ConfigurationWriteScope unit, CancellationToken cancellationToken = default);

    /// <summary>The condition a member of a domain meets when a workspace has a link to it, whatever the relationship (FDW-10411).</summary>
    /// <param name="kinds">The kinds the domain's members are linked as.</param>
    /// <param name="workspace">The workspace, by name.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The condition, which <see cref="MemberScope.Within"/> adds to a query; otherwise the refusal when the workspace is not there or the caller may not view it.</returns>
    Task<Result<IFilterNode>> InWorkspace(IReadOnlyList<string> kinds, string workspace, CancellationToken cancellationToken = default);

    /// <summary>Judges whether the caller may add a thing to the default workspace, where one that states no place is put (FDW-11040).</summary>
    /// <param name="request">The thing to be placed.</param>
    /// <param name="cancellationToken">Cancels the judgment.</param>
    /// <returns>True when the caller may; false when the workspace refuses the caller; a failure when it cannot be judged.</returns>
    Task<Result<bool>> JudgeDefaultPlace(PlacementRequest request, CancellationToken cancellationToken = default);
}
