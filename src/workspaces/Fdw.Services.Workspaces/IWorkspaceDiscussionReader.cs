using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;
using System;

namespace Fdw.Services.Workspaces;

/// <summary>
/// Reads the notes about one thing from the workspace it is in and every workspace the reader may view that it was promoted out of (FDW-8984).
/// </summary>
/// <remarks>
/// A promotion keeps a thing's Id and leaves its discussion in the workspace it was raised in, so what was said about a thing is read by its subject
/// across the workspaces the promotion record names. Every note is read as the caller, so the row-level policy applies, and every source workspace is
/// asked <see cref="IWorkspaceAccessPolicy.MayView"/> first: one the caller may not view leaves its notes out and is not said to exist.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IWorkspaceDiscussionReader
{
    /// <summary>Reads the notes about one subject raised in a workspace and in the workspaces the subject was promoted out of that the caller may view, newest first.</summary>
    /// <param name="workspace">The workspace, which the caller has already been checked to view, </param>
    /// <param name="subjectKind">The subject's kind, a <c>WorkspaceItemTypes</c> name.</param>
    /// <param name="subjectId">The subject's Id.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The notes, none when there are none; the failure reading them or deciding who may view a source, passed up as it was.</returns>
    Task<Result<IReadOnlyList<WorkspaceNoteAbout>>> About(
        IWorkspaceImplementationConfiguration workspace, string subjectKind, Guid subjectId, CancellationToken cancellationToken = default);
}
