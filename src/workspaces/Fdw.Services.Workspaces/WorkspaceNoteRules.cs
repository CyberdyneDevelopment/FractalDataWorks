using System;
using System.Linq;
using Fdw.Results;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces;

/// <summary>The rules a note must meet before it is written or marked answered, each refused with its own coded result (FDW-8978).</summary>
/// <remarks>
/// What a kind allows is read from the kind's properties (<see cref="IWorkspaceNoteKind.CanBeAnswered"/>, <see cref="IWorkspaceNoteKind.NeedsParent"/>), never from its name.
/// </remarks>
public static class WorkspaceNoteRules
{
    /// <summary>Gets the note kinds, in name order.</summary>
    /// <returns>The kind names, comma separated.</returns>
    public static string KindNames() => string.Join(", ", WorkspaceNoteKinds.All().Select(kind => kind.Name).OrderBy(name => name, StringComparer.Ordinal));

    /// <summary>Decides which kind a note is.</summary>
    /// <param name="workspaceName">The workspace the note is written in.</param>
    /// <param name="kindName">The kind the note names.</param>
    /// <param name="logger">The logger the refusal is recorded with.</param>
    /// <returns>Success with the kind; <c>WorkspaceNoteKindNotStated</c> when none is named; <c>WorkspaceNoteKindUnknown</c> when it is not a <see cref="WorkspaceNoteKinds"/> option.</returns>
    [ReturnsResultCodeRange(20013, 20014)]
    public static Result<IWorkspaceNoteKind> Kind(string workspaceName, string? kindName, ILogger logger)
    {
        if (string.IsNullOrWhiteSpace(kindName))
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceNoteKindNotStated"), logger,
                ResultDetails.Create("name", workspaceName, "kinds", KindNames()));
        }

        var kind = WorkspaceNoteKinds.ByName(kindName);
        return ReferenceEquals(kind, WorkspaceNoteKinds.NotFound)
            ? Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceNoteKindUnknown"), logger,
                ResultDetails.Create("name", workspaceName, "kind", kindName, "kinds", KindNames()))
            : Result<IWorkspaceNoteKind>.Succeeded(kind);
    }

    /// <summary>Decides whether a note's parent is as its kind requires.</summary>
    /// <param name="workspaceName">The workspace the note is written in.</param>
    /// <param name="kind">The note's kind.</param>
    /// <param name="parentNoteId">The parent the note names, if any.</param>
    /// <param name="parent">The current note of this workspace with that id, or null when this workspace holds none.</param>
    /// <param name="subjectKind">The subject kind the note names.</param>
    /// <param name="subjectId">The subject the note names.</param>
    /// <param name="logger">The logger the refusal is recorded with.</param>
    /// <returns>
    /// Success; <c>WorkspaceNoteParentRequired</c> or <c>WorkspaceNoteParentNotAllowed</c> as the kind decides; <c>WorkspaceChildNotFound</c> when this workspace holds
    /// no such note (a note of another workspace is told from none by nobody); <c>WorkspaceNoteParentMismatch</c> when the parent is about another subject.
    /// </returns>
    [ReturnsResultCodes(30000)]
    [ReturnsResultCodeRange(20016, 20018)]
    public static Result Parent(
        string workspaceName, IWorkspaceNoteKind kind, Guid? parentNoteId, INoteImplementationConfiguration? parent, string subjectKind, Guid subjectId, ILogger logger)
    {
        if (!kind.NeedsParent)
        {
            return parentNoteId is { } unwanted
                ? Failure.From(
                    WorkspacesResultCodes.ByName("WorkspaceNoteParentNotAllowed"), logger,
                    ResultDetails.Create("name", workspaceName, "kind", kind.Name, "parentNoteId", unwanted))
                : Result.Succeeded();
        }

        if (parentNoteId is not { } parentId)
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceNoteParentRequired"), logger,
                ResultDetails.Create("name", workspaceName, "kind", kind.Name));
        }

        if (parent is null)
        {
            return Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceChildNotFound"), logger,
                ResultDetails.Create("name", workspaceName, "kind", "note", "id", parentId));
        }

        return string.Equals(parent.SubjectType, subjectKind, StringComparison.Ordinal) && parent.SubjectId == subjectId
            ? Result.Succeeded()
            : Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceNoteParentMismatch"), logger,
                ResultDetails.Create("name", workspaceName, "subjectKind", subjectKind, "subjectId", subjectId)
                    .With("parentNoteId", parentId)
                    .With("parentSubjectKind", parent.SubjectType)
                    .With("parentSubjectId", parent.SubjectId));
    }

    /// <summary>Decides whether a note can be marked answered or reopened.</summary>
    /// <param name="workspaceName">The workspace the note is in.</param>
    /// <param name="noteId">The note's id.</param>
    /// <param name="kind">The note's kind.</param>
    /// <param name="logger">The logger the refusal is recorded with.</param>
    /// <returns>Success, or <c>WorkspaceNoteCannotBeAnswered</c> when the note's kind is not a question.</returns>
    [ReturnsResultCodes(20019)]
    public static Result Answerable(string workspaceName, Guid noteId, IWorkspaceNoteKind kind, ILogger logger) =>
        kind.CanBeAnswered
            ? Result.Succeeded()
            : Failure.From(
                WorkspacesResultCodes.ByName("WorkspaceNoteCannotBeAnswered"), logger,
                ResultDetails.Create("name", workspaceName, "noteId", noteId, "kind", kind.Name));
}
