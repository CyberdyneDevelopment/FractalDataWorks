using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;

namespace Fdw.Services.Workspaces.Results;

/// <summary>
/// The workspace readiness report found no <c>WorkspaceReadinessCounts</c> option for a count it was asked to make (FDW-8984).
/// </summary>
/// <remarks>
/// A fault in the platform's own code, not in the request: the report counts through the options the collection holds, so a miss means a lookup named
/// an option that is not there. It is told as a server error, never as a count of nothing. HTTP 500.
/// </remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceReadinessCountUnknown", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceReadinessCountUnknownCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceReadinessCountUnknownCode"/> class.</summary>
    public WorkspaceReadinessCountUnknownCode()
        : base(90026, "WorkspaceReadinessCountUnknown",
            ResultSeverities.ByName("Error"),
            "The readiness report of workspace '{workspace}' has no count of that name to make",
            isRetryable: false)
    {
    }
}
