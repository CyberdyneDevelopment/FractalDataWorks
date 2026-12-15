using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>
/// Caller-input validation, HTTP 400 (FDW-9443). A workspace's type is set when it is made and never changed: a workspace that holds promoted things must not become one that holds development work, and the promotion records of a development workspace describe what it was. The message is shown to the caller.
/// </summary>
/// <remarks>
/// 
/// </remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceImplementationChangeRefused", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceImplementationChangeRefusedCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceImplementationChangeRefusedCode"/> class.</summary>
    public WorkspaceImplementationChangeRefusedCode()
        : base(20064, "WorkspaceImplementationChangeRefused",
            ResultSeverities.ByName("Error"),
            "Workspace '{name}' rejected: implementation '{value}' cannot replace '{current}': a workspace's implementation is set when it is made",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller the implementation they stated: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
