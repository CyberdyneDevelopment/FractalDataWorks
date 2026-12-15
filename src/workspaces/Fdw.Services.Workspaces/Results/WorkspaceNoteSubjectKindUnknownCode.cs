using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>A note named a subject kind that is neither a WorkspaceResourceKinds option nor the workspace itself (FDW-8978).</summary>
/// <remarks>HTTP 400. The same refusal answers a blank subject kind, which the old check refused as WorkspaceNoteInvalid.</remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceNoteSubjectKindUnknown", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceNoteSubjectKindUnknownCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceNoteSubjectKindUnknownCode"/> class.</summary>
    public WorkspaceNoteSubjectKindUnknownCode()
        : base(20015, "WorkspaceNoteSubjectKindUnknown",
            ResultSeverities.ByName("Error"),
            "Note in workspace '{name}' rejected: '{subjectKind}' is not a subject kind; the subject kinds are {kinds}",
            isRetryable: false)
    {
    }

    /// <inheritdoc />
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
