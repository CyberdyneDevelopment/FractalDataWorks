using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>A request to mark a note answered did not say whether it is answered or open (FDW-8978).</summary>
/// <remarks>HTTP 400. The answered value is a choice the caller makes, so there is none assumed (FDW-8978).</remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceNoteAnswerNotStated", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceNoteAnswerNotStatedCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceNoteAnswerNotStatedCode"/> class.</summary>
    public WorkspaceNoteAnswerNotStatedCode()
        : base(20024, "WorkspaceNoteAnswerNotStated",
            ResultSeverities.ByName("Error"),
            "Note in workspace '{name}' rejected: it does not say whether the question is answered",
            isRetryable: false)
    {
    }

    /// <inheritdoc />
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
