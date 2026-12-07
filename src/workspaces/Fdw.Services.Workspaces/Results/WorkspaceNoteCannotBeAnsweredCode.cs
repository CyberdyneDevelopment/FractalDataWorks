using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>A note of a kind that is not a question was marked answered or reopened (FDW-8978).</summary>
/// <remarks>HTTP 400.</remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceNoteCannotBeAnswered", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceNoteCannotBeAnsweredCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceNoteCannotBeAnsweredCode"/> class.</summary>
    public WorkspaceNoteCannotBeAnsweredCode()
        : base(20019, "WorkspaceNoteCannotBeAnswered",
            ResultSeverities.ByName("Error"),
            "Note '{noteId}' in workspace '{name}' is a {kind} and cannot be marked answered",
            isRetryable: false)
    {
    }

    /// <inheritdoc />
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
