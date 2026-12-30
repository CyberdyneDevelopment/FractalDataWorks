using System.Diagnostics.CodeAnalysis;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Workspaces.Abstractions;

/// <summary>The subject's kind states no label: no package registered a label source for it, so nothing looked the subject up. This says nothing about whether the subject exists.</summary>
[ExcludeFromCodeCoverage]
[TypeOption(typeof(WorkspaceSubjectLabelStates), "KindStatesNoLabel")]
public sealed class KindStatesNoLabelWorkspaceSubjectLabelStateOption : WorkspaceSubjectLabelStateBase
{
    /// <summary>Initializes a new instance of the <see cref="KindStatesNoLabelWorkspaceSubjectLabelStateOption"/> class.</summary>
    public KindStatesNoLabelWorkspaceSubjectLabelStateOption() : base("KindStatesNoLabel")
    {
    }
}
