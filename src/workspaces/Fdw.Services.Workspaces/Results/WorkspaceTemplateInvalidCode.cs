using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>A workspace template was stated without a name or without what its workspaces are called.</summary>
/// <remarks>Caller-input validation: HTTP 400.</remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceTemplateInvalid", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceTemplateInvalidCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceTemplateInvalidCode"/> class.</summary>
    public WorkspaceTemplateInvalidCode()
        : base(20068, "WorkspaceTemplateInvalid",
            ResultSeverities.ByName("Error"),
            "The workspace template '{name}' was not saved: {reason}",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
