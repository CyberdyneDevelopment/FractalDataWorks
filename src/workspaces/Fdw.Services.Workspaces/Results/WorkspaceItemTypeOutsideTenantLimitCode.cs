using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>An item type was to be put on what a workspace holds, and the tenant does not let its workspaces hold it.</summary>
/// <remarks>Caller-input validation: HTTP 400. The setting <c>WorkspaceItemTypeLimit</c> in force for the tenant names the types its workspaces may hold.</remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceItemTypeOutsideTenantLimit", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceItemTypeOutsideTenantLimitCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceItemTypeOutsideTenantLimitCode"/> class.</summary>
    public WorkspaceItemTypeOutsideTenantLimitCode()
        : base(20067, "WorkspaceItemTypeOutsideTenantLimit",
            ResultSeverities.ByName("Error"),
            "'{name}' cannot hold the item type '{itemType}': the setting WorkspaceItemTypeLimit lets the workspaces of this tenant hold only {allowed}",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
