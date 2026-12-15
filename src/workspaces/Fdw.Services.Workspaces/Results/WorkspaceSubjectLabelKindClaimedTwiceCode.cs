using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Services.Workspaces.Results;

/// <summary>Two label sources state one subject kind.</summary>
/// <remarks>A fault in how the host was assembled, not the caller's: HTTP 500, raised at Initialize so the host does not start (FDW-8978).</remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceSubjectLabelKindClaimedTwice", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceSubjectLabelKindClaimedTwiceCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceSubjectLabelKindClaimedTwiceCode"/> class.</summary>
    public WorkspaceSubjectLabelKindClaimedTwiceCode()
        : base(90060, "WorkspaceSubjectLabelKindClaimedTwice",
            ResultSeverities.ByName("Critical"),
            "Subject kind '{subjectKind}' has more than one label source ({sources}); a kind has one",
            isRetryable: false)
    {
    }
}
