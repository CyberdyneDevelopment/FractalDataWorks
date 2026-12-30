using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>The caller may view the workspace but neither writes it nor wrote the note they tried to mark answered (FDW-8978).</summary>
/// <remarks>Category 10 (Forbidden), HTTP 403, like <see cref="WorkspaceWriteNotPermittedCode"/>.</remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceNoteAnswerNotPermitted", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceNoteAnswerNotPermittedCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceNoteAnswerNotPermittedCode"/> class.</summary>
    public WorkspaceNoteAnswerNotPermittedCode()
        : base(100060, "WorkspaceNoteAnswerNotPermitted",
            ResultSeverities.ByName("Error"),
            "Note '{noteId}' in workspace '{name}' cannot be answered by this caller: only a writer of the workspace or the note's author may",
            isRetryable: false)
    {
    }

    /// <inheritdoc />
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
