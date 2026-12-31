using Fdw.Results;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>Keeps the workspace owner's own membership row from being removed or demoted.</summary>
/// <remarks>
/// The owner (<see cref="IWorkspaceImplementationConfiguration.OwnerUserId"/>) is always an owner: no
/// endpoint changes it. A member row that names the owner at a lower role, or a removed one, would list
/// members that contradict who owns the workspace, so both are refused with the reason (FDW-1071).
/// </remarks>
internal static class WorkspaceOwnerMembership
{
    /// <summary>Refuses removing the owner's own membership.</summary>
    /// <param name="workspace">The workspace.</param>
    /// <param name="member">The membership being removed.</param>
    /// <param name="logger">The logger.</param>
    [ReturnsResultCodes(20009)]
    internal static Result MayRemove(IWorkspaceImplementationConfiguration workspace, WorkspaceMemberConfiguration member, ILogger logger)
        => IsOwners(workspace, member) ? Refuse(workspace, "removed", logger) : Result.Succeeded();

    /// <summary>Refuses moving the owner's own membership to a role other than Owner.</summary>
    /// <param name="workspace">The workspace.</param>
    /// <param name="member">The membership being changed.</param>
    /// <param name="newRole">The role it would hold.</param>
    /// <param name="logger">The logger.</param>
    [ReturnsResultCodes(20009)]
    internal static Result MayChange(
        IWorkspaceImplementationConfiguration workspace, WorkspaceMemberConfiguration member, IWorkspaceRole newRole, ILogger logger)
        => IsOwners(workspace, member) && !ReferenceEquals(newRole, WorkspaceMemberRoles.Owner)
            ? Refuse(workspace, "demoted", logger)
            : Result.Succeeded();

    private static bool IsOwners(IWorkspaceImplementationConfiguration workspace, WorkspaceMemberConfiguration member)
        => ReferenceEquals(WorkspaceSubjectTypes.ByName(member.SubjectType), WorkspaceSubjectTypes.User)
           && member.SubjectId == workspace.OwnerUserId;

    [ReturnsResultCodes(20009)]
    private static Result Refuse(IWorkspaceImplementationConfiguration workspace, string action, ILogger logger)
        => Failure.From(WorkspacesResultCodes.ByName("WorkspaceOwnerMembershipProtected"), logger, ResultDetails.Create("name", workspace.Name, "action", action));
}
