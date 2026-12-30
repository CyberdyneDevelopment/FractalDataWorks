using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>An item type a workspace still holds items of was to be taken off what it may hold.</summary>
/// <remarks>HTTP 409. Nothing is changed.</remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceItemTypeInUse", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceItemTypeInUseCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceItemTypeInUseCode"/> class.</summary>
    public WorkspaceItemTypeInUseCode()
        : base(41006, "WorkspaceItemTypeInUse",
            ResultSeverities.ByName("Error"),
            "Workspace '{name}' still holds items of type {itemType}, so the type cannot be removed from it",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
