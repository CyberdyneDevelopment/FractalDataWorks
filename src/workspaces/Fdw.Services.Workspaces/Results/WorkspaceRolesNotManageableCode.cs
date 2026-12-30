using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>The caller may view the workspace and may not decide which roles it has, what each may do or what the workspace holds.</summary>
/// <remarks>HTTP 403. The owner, a Steward and a holder of <c>workspaces:members</c> may.</remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceRolesNotManageable", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceRolesNotManageableCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceRolesNotManageableCode"/> class.</summary>
    public WorkspaceRolesNotManageableCode()
        : base(100011, "WorkspaceRolesNotManageable",
            ResultSeverities.ByName("Error"),
            "The roles of workspace '{name}' cannot be changed by this caller: {reason}",
            isRetryable: false)
    {
    }
}
