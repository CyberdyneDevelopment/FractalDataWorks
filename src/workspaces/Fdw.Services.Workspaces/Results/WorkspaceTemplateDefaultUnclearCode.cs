using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;
using Fdw.Results;
using Fdw.Results.Abstractions;

namespace Fdw.Services.Workspaces.Results;

/// <summary>A workspace was to be made from no template in particular and the tenant has no template that is the default, or more than one.</summary>
/// <remarks>HTTP 409. Nothing is guessed: the request names a template, or an administrator says which one is the default.</remarks>
[TypeOption(typeof(WorkspacesResultCodes), "WorkspaceTemplateDefaultUnclear", RestrictToCurrentCompilation = true)]
[ExcludeFromCodeCoverage]
public sealed class WorkspaceTemplateDefaultUnclearCode : WorkspacesResultCodeBase
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceTemplateDefaultUnclearCode"/> class.</summary>
    public WorkspaceTemplateDefaultUnclearCode()
        : base(41007, "WorkspaceTemplateDefaultUnclear",
            ResultSeverities.ByName("Error"),
            "'{name}' was not made: it names no workspace template, and {reason}",
            isRetryable: false)
    {
    }

    /// <summary>Shows the caller why the request was refused: the message is written for them.</summary>
    /// <param name="details">The details formatted into the message.</param>
    /// <returns>The formatted message.</returns>
    public override string? FormatClientMessage(IResultDetails? details = null) => FormatMessage(details);
}
