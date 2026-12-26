using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>A workspace owns an item of a type this host does not have.</summary>
/// <remarks>HTTP 409. Nothing is changed.</remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceOwnedItemTypeUnknown", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceOwnedItemTypeUnknownCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceOwnedItemTypeUnknownCode"/> class.</summary>
    public WorkspaceOwnedItemTypeUnknownCode()
        : base(41009, "WorkspaceOwnedItemTypeUnknown",
            ResultSeverities.ByName("Error"),
            "The change to workspace '{name}' was not made: it owns the item {item} of type '{itemType}', which this host does not have. Install the package "
            + "that has the type, or let the workspace's owner or a member who manages its items detach the link {link}",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
