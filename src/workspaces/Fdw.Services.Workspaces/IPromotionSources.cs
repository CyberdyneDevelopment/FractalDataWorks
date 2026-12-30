using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Workspaces;

/// <summary>
/// Reads where a promoted thing came from: the one reader of the promotion record (FDW-8984).
/// </summary>
/// <remarks>
/// <para>
/// A promotion moves a thing out of a workspace that holds development work into one that accepts it, and records the move on the workspace it went into.
/// A thing that was promoted more than once has a hop per move. Every read of where a thing came from asks here, so the data set, store and container
/// reads, the discussion read, the documents read and the open-question check cannot disagree about the record.
/// </para>
/// <para>
/// It decides nothing about who may do what beyond what it states: a source workspace is named, and its items are read, only for a reader who may view
/// it (<see cref="IWorkspaceAccessPolicy.MayView"/>). A workspace the reader cannot see is left out and is not said to exist.
/// </para>
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IPromotionSources
{
    /// <summary>Reads every move of one thing that led to <paramref name="workspace"/>, newest first.</summary>
    /// <param name="workspace">The workspace the thing is in now.</param>
    /// <param name="resourceType">The thing's kind, a <c>WorkspaceItemTypes</c> name.</param>
    /// <param name="resourceId">The thing's Id.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The hops, none when the thing was never promoted into it; a failure when a workspace on the way cannot be read or the record returns to one.</returns>
    Task<Result<IReadOnlyList<PromotionHop>>> Hops(
        IWorkspaceImplementationConfiguration workspace, string resourceType, Guid resourceId, CancellationToken cancellationToken = default);

    /// <summary>Reads the workspaces one thing was promoted out of, that the calling user may view.</summary>
    /// <param name="workspace">The workspace the thing is in now.</param>
    /// <param name="resourceType">The thing's kind, a <c>WorkspaceItemTypes</c> name.</param>
    /// <param name="resourceId">The thing's Id.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// The viewable sources, newest first, none when there are none; a workspace the caller may not view is left out. A failure when a viewing decision
    /// cannot be made, passed up as the policy gave it, so an undetermined answer is never read as a refusal.
    /// </returns>
    Task<Result<IReadOnlyList<IWorkspaceImplementationConfiguration>>> ViewableSources(
        IWorkspaceImplementationConfiguration workspace, string resourceType, Guid resourceId, CancellationToken cancellationToken = default);

    /// <summary>Reads where one thing came from: its newest hop.</summary>
    /// <param name="resourceType">The thing's kind, a <c>WorkspaceItemTypes</c> name.</param>
    /// <param name="resourceId">The thing's Id.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// Where it came from; null when it was never promoted. The source workspace is named only when the caller may view it.
    /// </returns>
    Task<Result<WorkspacePromotedFrom?>> PromotedFrom(string resourceType, Guid resourceId, CancellationToken cancellationToken = default);

    /// <summary>Reads where every thing the workspace holds that was promoted into it came from, in one read.</summary>
    /// <param name="workspace">The workspace.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>
    /// Each promoted thing's newest hop by its kind and Id; a thing that was never promoted is not in it. The source workspaces are read together, never one at
    /// a time, and a source is named only when the caller may view it.
    /// </returns>
    Task<Result<IReadOnlyDictionary<(string ResourceType, Guid ResourceId), WorkspacePromotedFrom>>> PromotedFromIn(
        IWorkspaceImplementationConfiguration workspace, CancellationToken cancellationToken = default);
}
