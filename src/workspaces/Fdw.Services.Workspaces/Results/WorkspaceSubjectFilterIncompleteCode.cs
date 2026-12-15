using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Services.Workspaces.Results;

/// <summary>A read about one thing stated only half of it: a subject kind without an id, or an id without a kind (FDW-8984).</summary>
/// <remarks>
/// Notes and documents are read about a subject, which is a kind and an id together. Answering with every note when only one of them is stated would be a
/// different question from the one asked, so the read is refused and says which part is missing. HTTP 400.
/// </remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceSubjectFilterIncomplete", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceSubjectFilterIncompleteCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceSubjectFilterIncompleteCode"/> class.</summary>
    public WorkspaceSubjectFilterIncompleteCode()
        : base(20036, "WorkspaceSubjectFilterIncomplete",
            ResultSeverities.ByName("Error"),
            "Read of workspace '{name}' refused: a subject is a kind and an id together, and the {missing} is not stated",
            isRetryable: false)
    {
    }
}
