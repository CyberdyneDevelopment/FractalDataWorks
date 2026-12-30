using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Workspaces.Abstractions;

/// <summary>The states of a note's subject label: resolved, the subject's kind states no label, or the subject was not found (FDW-8978).</summary>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(WorkspaceSubjectLabelStateBase), typeof(IWorkspaceSubjectLabelState), typeof(WorkspaceSubjectLabelStates))]
public abstract partial class WorkspaceSubjectLabelStates : TypeCollectionBase<WorkspaceSubjectLabelStateBase, IWorkspaceSubjectLabelState>
{
    // DO NOT IMPLEMENT BY HAND! Source generator populates ByName/ById/All/NotFound.
}
