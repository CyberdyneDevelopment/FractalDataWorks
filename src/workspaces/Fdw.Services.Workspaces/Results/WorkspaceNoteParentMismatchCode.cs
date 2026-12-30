using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>A reply names a parent that is about another subject (FDW-8978).</summary>
/// <remarks>HTTP 400. A parent in another workspace, or no parent at all, is not this code: both answer WorkspaceChildNotFound, so a note of another workspace cannot be told from none.</remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceNoteParentMismatch", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceNoteParentMismatchCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceNoteParentMismatchCode"/> class.</summary>
    public WorkspaceNoteParentMismatchCode()
        : base(20018, "WorkspaceNoteParentMismatch",
            ResultSeverities.ByName("Error"),
            "Note in workspace '{name}' rejected: it is about {subjectKind} {subjectId} and the note it answers, {parentNoteId}, is about {parentSubjectKind} {parentSubjectId}",
            isRetryable: false)
    {
    }

    /// <inheritdoc />
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
