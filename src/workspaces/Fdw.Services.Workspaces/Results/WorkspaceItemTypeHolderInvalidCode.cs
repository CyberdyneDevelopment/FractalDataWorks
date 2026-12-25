using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Services.Workspaces.Results;

/// <summary>A workspace resource kind states how its links are found in a way the registered kinds cannot answer.</summary>
/// <remarks>A fault in how the host was assembled, not the caller's: HTTP 500, raised at Initialize so the host does not start (FDW-8740).</remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceItemTypeHolderInvalid", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceItemTypeHolderInvalidCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceItemTypeHolderInvalidCode"/> class.</summary>
    public WorkspaceItemTypeHolderInvalidCode()
        : base(90062, "WorkspaceItemTypeHolderInvalid",
            ResultSeverities.ByName("Critical"),
            "Workspace resource kind '{kind}' is held by '{holder}', which cannot be: {reason}. A kind must say how its links are found, so a delete of a thing of it retires them",
            isRetryable: false)
    {
    }
}
