using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>A workspace or a template stated an item type that is stated twice, or that is part of another and so goes with it.</summary>
/// <remarks>Caller-input validation: HTTP 400.</remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceItemTypeStatedWrongly", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceItemTypeStatedWronglyCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceItemTypeStatedWronglyCode"/> class.</summary>
    public WorkspaceItemTypeStatedWronglyCode()
        : base(20064, "WorkspaceItemTypeStatedWrongly",
            ResultSeverities.ByName("Error"),
            "'{name}' cannot hold the item type '{itemType}': {reason}",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
