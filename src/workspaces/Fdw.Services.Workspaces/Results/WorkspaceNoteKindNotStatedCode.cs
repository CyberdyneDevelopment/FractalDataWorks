using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>A note was written without saying what it is (FDW-8978).</summary>
/// <remarks>HTTP 400. A kind is a choice the caller makes, so there is no default kind (FDW-8978).</remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceNoteKindNotStated", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceNoteKindNotStatedCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceNoteKindNotStatedCode"/> class.</summary>
    public WorkspaceNoteKindNotStatedCode()
        : base(20013, "WorkspaceNoteKindNotStated",
            ResultSeverities.ByName("Error"),
            "Note in workspace '{name}' rejected: it states no kind; the kinds are {kinds}",
            isRetryable: false)
    {
    }

    /// <inheritdoc />
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
