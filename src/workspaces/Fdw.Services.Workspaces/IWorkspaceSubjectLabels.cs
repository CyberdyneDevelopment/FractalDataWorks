using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fdw.Results;

namespace Fdw.Services.Workspaces;

/// <summary>Answers the labels of the subjects of notes from the packages that own the subjects' kinds (FDW-8978).</summary>
[ReturnsResultCodeRange(20000, 139999)]
[ReturnsResultCodeRange(150000, 159999)]
public interface IWorkspaceSubjectLabels
{
    /// <summary>Gets the label of one subject.</summary>
    /// <param name="subjectKind">The subject's kind.</param>
    /// <param name="subjectId">The subject's durable id.</param>
    /// <param name="cancellationToken">A token to cancel the read.</param>
    /// <returns>
    /// Success with the label and its state: <c>Resolved</c>, <c>KindStatesNoLabel</c> when no source is registered for the kind, or <c>SubjectNotFound</c>;
    /// a failure, passed up unchanged, when the owning package's read failed.
    /// </returns>
    Task<Result<WorkspaceSubjectLabel>> Of(string subjectKind, Guid subjectId, CancellationToken cancellationToken = default);

    /// <summary>Gets the labels of several subjects, one read of each kind's source however many subjects of the kind there are.</summary>
    /// <param name="subjects">The subjects, each a kind and a durable id; repeats are read once.</param>
    /// <param name="cancellationToken">A token to cancel the reads.</param>
    /// <returns>Success with the label and state of every subject asked for; a failure, passed up unchanged, when a source's read failed.</returns>
    Task<Result<IReadOnlyDictionary<(string Kind, Guid Id), WorkspaceSubjectLabel>>> Of(
        IEnumerable<(string Kind, Guid Id)> subjects, CancellationToken cancellationToken = default);
}
