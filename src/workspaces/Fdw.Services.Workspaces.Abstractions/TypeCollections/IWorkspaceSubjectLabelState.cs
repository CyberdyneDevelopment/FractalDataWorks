using Fdw.Collections;

namespace Fdw.Services.Workspaces.Abstractions;

/// <summary>What a note's subject label answer says about the label (FDW-8978).</summary>
public interface IWorkspaceSubjectLabelState : ITypeOption<int, WorkspaceSubjectLabelStateBase>
{
}
