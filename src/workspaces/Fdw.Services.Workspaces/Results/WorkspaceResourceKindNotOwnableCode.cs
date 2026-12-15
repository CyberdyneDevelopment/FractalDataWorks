using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>
/// An attach request for the Owns relationship named a kind that states it cannot be owned (FDW-8980).
/// </summary>
/// <remarks>
/// Caller-input validation: HTTP 400. The same kind attached with another relationship is not refused for this reason.
/// </remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceResourceKindNotOwnable", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceResourceKindNotOwnableCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceResourceKindNotOwnableCode"/> class.</summary>
    public WorkspaceResourceKindNotOwnableCode()
        : base(20061, "WorkspaceResourceKindNotOwnable",
            ResultSeverities.ByName("Error"),
            "Workspace '{name}' rejected: a {kind} cannot be owned by a workspace, so it cannot be attached as owned. The kinds that can be owned are: {kinds}",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
