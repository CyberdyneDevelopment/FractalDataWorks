using System.Diagnostics.CodeAnalysis;
using Fdw.Collections;
using Fdw.Collections.Attributes;

namespace Fdw.Services.Workspaces.Abstractions;

/// <summary>The roles every workspace has: Owner and Steward, which hold every right.</summary>
/// <remarks>
/// They are code so that a workspace always has someone who can put it right. Every other role is a row of the workspace (<c>workspace.WorkspaceRole</c>), copied from the
/// template it was made from, and a workspace may not state a role with one of these names. A name that is neither grants nothing.
/// </remarks>
[ExcludeFromCodeCoverage]
[TypeCollection(typeof(WorkspaceMemberRoleBase), typeof(IWorkspaceMemberRole), typeof(WorkspaceMemberRoles))]
public abstract partial class WorkspaceMemberRoles : TypeCollectionBase<WorkspaceMemberRoleBase, IWorkspaceMemberRole>
{
}
