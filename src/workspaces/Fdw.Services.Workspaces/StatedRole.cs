using System.Collections.Generic;

namespace Fdw.Services.Workspaces;

/// <summary>A role as a request states it, for a workspace or for a template.</summary>
/// <param name="Name">The role's name.</param>
/// <param name="Rank">Its rank: a member may grant or change only roles at or below their own.</param>
/// <param name="MayChangeWorkspace">Whether it may change the workspace itself.</param>
/// <param name="MayManageMembers">Whether it may add, change and remove members.</param>
/// <param name="Rights">What it may do with the items of each type.</param>
public sealed record StatedRole(string Name, int Rank, bool MayChangeWorkspace, bool MayManageMembers, IReadOnlyList<StatedRoleRight> Rights);
