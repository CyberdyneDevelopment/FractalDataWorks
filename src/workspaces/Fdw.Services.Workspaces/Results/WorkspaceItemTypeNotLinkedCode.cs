using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>An attach named an item type whose items name their workspace themselves.</summary>
/// <remarks>Caller-input validation: HTTP 400. Such an item is made in a workspace, or moved to one, by the routes of the package that owns it.</remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceItemTypeNotLinked", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceItemTypeNotLinkedCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceItemTypeNotLinkedCode"/> class.</summary>
    public WorkspaceItemTypeNotLinkedCode()
        : base(20065, "WorkspaceItemTypeNotLinked",
            ResultSeverities.ByName("Error"),
            "Workspace '{name}' cannot be given a {kind} by attaching it: a {kind} states its workspace itself",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
