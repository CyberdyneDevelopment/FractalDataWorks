using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>A note of a kind that answers no other note named a parent (FDW-8978).</summary>
/// <remarks>HTTP 400.</remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceNoteParentNotAllowed", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceNoteParentNotAllowedCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceNoteParentNotAllowedCode"/> class.</summary>
    public WorkspaceNoteParentNotAllowedCode()
        : base(20017, "WorkspaceNoteParentNotAllowed",
            ResultSeverities.ByName("Error"),
            "Note in workspace '{name}' rejected: a {kind} answers no note and note {parentNoteId} was named as its parent",
            isRetryable: false)
    {
    }

    /// <inheritdoc />
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
