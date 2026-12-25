using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>A template was to be saved as the default of a tenant that has another.</summary>
/// <remarks>HTTP 409. The other one is changed first.</remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceTemplateDefaultTaken", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceTemplateDefaultTakenCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceTemplateDefaultTakenCode"/> class.</summary>
    public WorkspaceTemplateDefaultTakenCode()
        : base(41008, "WorkspaceTemplateDefaultTaken",
            ResultSeverities.ByName("Error"),
            "Template '{name}' cannot be the default: '{other}' is",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
