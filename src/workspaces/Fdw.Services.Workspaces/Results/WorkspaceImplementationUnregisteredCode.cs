using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>
/// A server-state fault, not the caller's: HTTP 500 (FDW-9443). The row is read through the implementation its domain row names, so this means the row names a type no host registered. No type is assumed for it.
/// </summary>
/// <remarks>
/// 
/// </remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceImplementationUnregistered", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceImplementationUnregisteredCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceImplementationUnregisteredCode"/> class.</summary>
    public WorkspaceImplementationUnregisteredCode()
        : base(90015, "WorkspaceImplementationUnregistered",
            ResultSeverities.ByName("Error"),
            "Workspace '{name}' records implementation '{value}', which is not a registered workspace type (WorkspaceTypes)",
            isRetryable: false)
    {
    }

}
