using System;

namespace Fdw.Services.Workspaces;

/// <summary>A change that gives someone standing in a workspace, as it passes <see cref="IWorkspaceOwnedItemGate.Admit"/> (FDW-8121).</summary>
/// <param name="Kind">What gives the standing; the end of the change kind a record of it is filed under.</param>
/// <param name="SubjectType">Whether a user or a role is given it; null when whoever asks to join will be.</param>
/// <param name="SubjectId">Which one; null when whoever asks to join will be.</param>
/// <param name="Role">The member role given.</param>
public sealed record WorkspaceStandingGrant(string Kind, string? SubjectType, Guid? SubjectId, string Role)
{
    /// <summary>A member is added.</summary>
    /// <param name="subjectType">User or role.</param>
    /// <param name="subjectId">Which one.</param>
    /// <param name="role">The member role.</param>
    /// <returns>The grant.</returns>
    public static WorkspaceStandingGrant MemberAdded(string subjectType, Guid subjectId, string role) => new("MemberAdd", subjectType, subjectId, role);

    /// <summary>A member is given a role that stands higher than the one held.</summary>
    /// <param name="subjectType">User or role.</param>
    /// <param name="subjectId">Which one.</param>
    /// <param name="role">The new member role.</param>
    /// <returns>The grant.</returns>
    public static WorkspaceStandingGrant RoleRaised(string subjectType, Guid subjectId, string role) => new("RoleRaise", subjectType, subjectId, role);

    /// <summary>A request to join is approved.</summary>
    /// <param name="subjectType">User or role.</param>
    /// <param name="subjectId">Which one.</param>
    /// <param name="role">The member role granted.</param>
    /// <returns>The grant.</returns>
    public static WorkspaceStandingGrant RequestApproved(string subjectType, Guid subjectId, string role) =>
        new("RequestApprove", subjectType, subjectId, role);

    /// <summary>Joining without an approval is opened, or the role it gives is changed.</summary>
    /// <param name="role">The member role whoever joins is given.</param>
    /// <returns>The grant.</returns>
    public static WorkspaceStandingGrant AutoApprovalOpened(string role) => new("AutoApproveOpen", null, null, role);

    /// <summary>What a role may do is changed, so whoever holds it may do more.</summary>
    /// <param name="role">The member role.</param>
    /// <returns>The grant.</returns>
    public static WorkspaceStandingGrant RoleChanged(string role) => new("RoleChange", null, null, role);
}
