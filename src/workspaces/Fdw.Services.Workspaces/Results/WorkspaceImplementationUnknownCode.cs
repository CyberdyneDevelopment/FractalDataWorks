using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>
/// Caller-input validation, HTTP 400 (FDW-9443). The message is shown to the caller, who can state a name that is one.
/// </summary>
/// <remarks>
/// 
/// </remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceImplementationUnknown", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceImplementationUnknownCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceImplementationUnknownCode"/> class.</summary>
    public WorkspaceImplementationUnknownCode()
        : base(20063, "WorkspaceImplementationUnknown",
            ResultSeverities.ByName("Error"),
            "Workspace '{name}' rejected: implementation '{value}' is not a workspace type (WorkspaceTypes)",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller the implementation they stated: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
