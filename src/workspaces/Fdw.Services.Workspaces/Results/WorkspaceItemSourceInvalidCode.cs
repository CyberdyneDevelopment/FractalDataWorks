using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>An item type and the sources registered for it do not agree, so the workspace could not list its items.</summary>
/// <remarks>Found at Initialize, which refuses the host.</remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceItemSourceInvalid", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceItemSourceInvalidCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceItemSourceInvalidCode"/> class.</summary>
    public WorkspaceItemSourceInvalidCode()
        : base(90063, "WorkspaceItemSourceInvalid",
            ResultSeverities.ByName("Error"),
            "The item type '{itemType}' cannot be listed: {reason}",
            isRetryable: false)
    {
    }
}
