using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>
/// Caller-input validation, HTTP 400 (FDW-9443). A workspace is of one type, named by the implementation of its domain row, and no type is assumed for a request that states none. The message is shown to the caller.
/// </summary>
/// <remarks>
/// 
/// </remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceImplementationNotStated", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceImplementationNotStatedCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceImplementationNotStatedCode"/> class.</summary>
    public WorkspaceImplementationNotStatedCode()
        : base(20062, "WorkspaceImplementationNotStated",
            ResultSeverities.ByName("Error"),
            "Workspace '{name}' rejected: the request states no implementation; state one of the workspace types (WorkspaceTypes)",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller the implementation they stated: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
