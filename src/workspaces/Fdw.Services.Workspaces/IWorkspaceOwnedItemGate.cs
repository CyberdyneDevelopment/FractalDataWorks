using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Workspaces;

/// <summary>
/// What a change of a workspace passes when it takes something the workspace owns out of its owner's hands, or gives someone standing in a
/// workspace that owns something (FDW-8121).
/// </summary>
/// <remarks>
/// The workspaces package declares it and the package that owns the lent kinds implements it, over the one decision of who may change them. The
/// workspace's own write rule has been asked before this is: this asks what that rule does not, whether a caller who is no member of the owner may,
/// and whether what they do is recorded. A change goes through the delegate, so nothing is changed when the answer is no, and what is recorded is
/// recorded before the change.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IWorkspaceOwnedItemGate
{
    /// <summary>Makes a change that releases resources of a workspace, once the caller may release every one of them.</summary>
    /// <param name="workspace">The workspace, as stored.</param>
    /// <param name="released">The resource rows the change releases; those that are not owned, or whose kind is not decided, pass.</param>
    /// <param name="change">The change.</param>
    /// <param name="cancellationToken">Cancels the decision and the change.</param>
    /// <returns>
    /// What the change answers; a refusal or a failure, with nothing changed, when one of the resources may not be released, when that cannot be
    /// decided, or when the record of it cannot be kept.
    /// </returns>
    Task<Result> Release(
        IWorkspaceImplementationConfiguration workspace, IReadOnlyList<WorkspaceResourceConfiguration> released,
        Func<CancellationToken, Task<Result>> change, CancellationToken cancellationToken = default);

    /// <summary>Makes a change that gives someone standing in a workspace, once the caller may give it.</summary>
    /// <param name="workspace">The workspace as stored, before the change: the caller's own standing is read from it.</param>
    /// <param name="grant">What is given, and to whom.</param>
    /// <param name="change">The change.</param>
    /// <param name="cancellationToken">Cancels the decision and the change.</param>
    /// <returns>
    /// What the change answers; a refusal or a failure, with nothing changed, when the workspace owns something the caller may not give standing
    /// over, when that cannot be decided, or when the record of it cannot be kept. A workspace that owns nothing decided passes.
    /// </returns>
    Task<Result> Admit(
        IWorkspaceImplementationConfiguration workspace, WorkspaceStandingGrant grant,
        Func<CancellationToken, Task<Result>> change, CancellationToken cancellationToken = default);
}
