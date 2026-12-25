using Fdw.Collections;

namespace Fdw.Services.Workspaces.Abstractions;

/// <summary>Base for the roles every workspace has.</summary>
/// <remarks>
/// No id is passed: it derives from the option's fully qualified type name. The database stores the name, so the name is the part of this contract that must not change
/// once rows exist.
/// </remarks>
public abstract class WorkspaceMemberRoleBase : TypeOptionBase<WorkspaceMemberRoleBase>, IWorkspaceMemberRole
{
    /// <summary>Initializes a new instance of the <see cref="WorkspaceMemberRoleBase"/> class.</summary>
    /// <param name="name">The role name, which is the value persisted.</param>
    /// <param name="holdsEveryRight">Whether the role holds every right in the workspace. The collection's NotFound option states none, so an unknown name grants nothing.</param>
    /// <param name="rank">The role's standing relative to the others; a higher rank outranks a lower one.</param>
    protected WorkspaceMemberRoleBase(string name, bool holdsEveryRight, int rank) : base(name)
    {
        HoldsEveryRight = holdsEveryRight;
        Rank = rank;
    }

    /// <inheritdoc />
    public bool HoldsEveryRight { get; }

    /// <inheritdoc />
    public int Rank { get; }

    /// <inheritdoc />
    public bool MayChangeWorkspace => HoldsEveryRight;

    /// <inheritdoc />
    public bool MayManageMembers => HoldsEveryRight;

    /// <inheritdoc />
    public WorkspaceItemRights RightsOn(IWorkspaceItemType itemType) => HoldsEveryRight ? WorkspaceItemRights.All : WorkspaceItemRights.None;
}
