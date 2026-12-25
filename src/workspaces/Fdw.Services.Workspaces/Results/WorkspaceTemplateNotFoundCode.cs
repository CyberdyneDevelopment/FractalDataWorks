using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>A template was asked for that the tenant does not have.</summary>
/// <remarks>HTTP 404.</remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceTemplateNotFound", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceTemplateNotFoundCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceTemplateNotFoundCode"/> class.</summary>
    public WorkspaceTemplateNotFoundCode()
        : base(30007, "WorkspaceTemplateNotFound",
            ResultSeverities.ByName("Error"),
            "There is no workspace template '{name}' here",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
