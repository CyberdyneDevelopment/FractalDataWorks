using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Workspaces.Abstractions;

/// <summary>The subject was found and its owning package gave its label.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(WorkspaceSubjectLabelStates), "Resolved")]
public sealed class ResolvedWorkspaceSubjectLabelStateOption : WorkspaceSubjectLabelStateBase
{
    /// <summary>Initializes a new instance of the <see cref="ResolvedWorkspaceSubjectLabelStateOption"/> class.</summary>
    public ResolvedWorkspaceSubjectLabelStateOption() : base("Resolved")
    {
    }
}
