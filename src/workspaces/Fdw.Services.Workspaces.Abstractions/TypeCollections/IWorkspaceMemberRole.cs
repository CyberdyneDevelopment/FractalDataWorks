using Fdw.Collections;

namespace Fdw.Services.Workspaces.Abstractions;

/// <summary>A role every workspace has, whatever roles it states itself.</summary>
public interface IWorkspaceMemberRole : ITypeOption<int, WorkspaceMemberRoleBase>, IWorkspaceRole
{
    /// <summary>Gets the role's name.</summary>
    new string Name { get; }
}
