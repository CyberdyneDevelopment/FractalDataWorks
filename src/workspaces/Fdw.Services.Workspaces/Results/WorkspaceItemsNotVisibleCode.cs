using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>The caller may view the workspace and no role of theirs lists the items of this type.</summary>
/// <remarks>HTTP 403.</remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceItemsNotVisible", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceItemsNotVisibleCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceItemsNotVisibleCode"/> class.</summary>
    public WorkspaceItemsNotVisibleCode()
        : base(100012, "WorkspaceItemsNotVisible",
            ResultSeverities.ByName("Error"),
            "Workspace '{name}' does not show this caller its items: {reason}",
            isRetryable: false)
    {
    }
}
