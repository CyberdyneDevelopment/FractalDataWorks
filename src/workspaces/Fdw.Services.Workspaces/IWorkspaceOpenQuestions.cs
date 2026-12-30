using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Workspaces;

/// <summary>
/// Reads the questions raised in a workspace that are not answered: the one definition of an open question (FDW-8984).
/// </summary>
/// <remarks>
/// A question is a current, undeleted note whose kind can be answered (<c>WorkspaceNoteKinds</c>, <c>CanBeAnswered</c>) and that its writer has not marked
/// answered. The readiness report counts them and a promotion refuses on them, so both ask here and cannot disagree. Notes are read as the caller.
/// </remarks>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IWorkspaceOpenQuestions
{
    /// <summary>Reads every open question raised in one workspace.</summary>
    /// <param name="workspaceId">The workspace's Id.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The open questions, oldest first, none when there are none; the failure reading the notes, passed up as it was.</returns>
    Task<Result<IReadOnlyList<WorkspaceOpenQuestion>>> RaisedIn(Guid workspaceId, CancellationToken cancellationToken = default);
}
