using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Services.Workspaces.Results;

/// <summary>A label source states a kind that is neither the workspace nor a registered workspace resource kind.</summary>
/// <remarks>A fault in how the host was assembled, not the caller's: HTTP 500, raised at Initialize so the host does not start (FDW-8978).</remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceSubjectLabelKindUnknown", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceSubjectLabelKindUnknownCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceSubjectLabelKindUnknownCode"/> class.</summary>
    public WorkspaceSubjectLabelKindUnknownCode()
        : base(90061, "WorkspaceSubjectLabelKindUnknown",
            ResultSeverities.ByName("Critical"),
            "Label source {source} states subject kind '{subjectKind}', which a note may not be about; the kinds are {kinds}",
            isRetryable: false)
    {
    }
}
