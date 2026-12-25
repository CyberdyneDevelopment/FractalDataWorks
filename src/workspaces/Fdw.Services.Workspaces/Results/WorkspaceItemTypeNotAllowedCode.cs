using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>An item was put in a workspace that does not hold items of its type.</summary>
/// <remarks>Caller-input validation: HTTP 400. The people who decide what the workspace holds may add the type to it.</remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceItemTypeNotAllowed", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceItemTypeNotAllowedCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceItemTypeNotAllowedCode"/> class.</summary>
    public WorkspaceItemTypeNotAllowedCode()
        : base(20063, "WorkspaceItemTypeNotAllowed",
            ResultSeverities.ByName("Error"),
            "Workspace '{name}' does not hold items of type {itemType}. It holds: {itemTypes}",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
