using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>A note named a kind that is not a WorkspaceNoteKinds option (FDW-8978).</summary>
/// <remarks>HTTP 400.</remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceNoteKindUnknown", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceNoteKindUnknownCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceNoteKindUnknownCode"/> class.</summary>
    public WorkspaceNoteKindUnknownCode()
        : base(20014, "WorkspaceNoteKindUnknown",
            ResultSeverities.ByName("Error"),
            "Note in workspace '{name}' rejected: '{kind}' is not a note kind; the kinds are {kinds}",
            isRetryable: false)
    {
    }

    /// <inheritdoc />
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
