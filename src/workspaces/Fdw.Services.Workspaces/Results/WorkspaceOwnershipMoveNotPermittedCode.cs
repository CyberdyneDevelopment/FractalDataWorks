using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>
/// An attach as owned would move a thing from a workspace that owns it now, and the caller may not change that workspace, or cannot see it (FDW-9475).
/// </summary>
/// <remarks>
/// Category 10 (Forbidden), like <see cref="WorkspaceWriteNotPermittedCode"/>: HTTP 403. Moving ownership changes both workspaces, so the caller must be able to
/// change each. The workspace that owns it now is not said, since the caller may not be able to see it. Nothing is written.
/// </remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceOwnershipMoveNotPermitted", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceOwnershipMoveNotPermittedCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceOwnershipMoveNotPermittedCode"/> class.</summary>
    public WorkspaceOwnershipMoveNotPermittedCode()
        : base(100010, "WorkspaceOwnershipMoveNotPermitted",
            ResultSeverities.ByName("Error"),
            "Workspace '{name}' cannot take ownership of {kind} {resourceId}: it is owned by a workspace this caller may not change",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
