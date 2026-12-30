using Fdw.Results;
using Fdw.Services.Workspaces.Abstractions;
using Fdw.Services.Workspaces.Results;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>
/// Checks a workspace's lifecycle values against the collections that define them.
/// </summary>
/// <remarks>
/// The database CHECK constraints refuse the same values, but only after the round trip and with a
/// message naming a constraint rather than a field. This is where a caller finds out what they got
/// wrong. The valid set is not restated here — it is read from the collections, so adding an option
/// does not need this file edited.
/// </remarks>
internal static class WorkspaceLifecycleValidator
{
    /// <summary>Validates a status, if one was supplied.</summary>
    /// <param name="workspaceName">The workspace being written, for the message.</param>
    /// <param name="status">The status, or null to skip.</param>
    /// <param name="logger">The logger.</param>
    [ReturnsResultCodes(20001)]
    internal static Result ValidateStatus(string workspaceName, string? status, ILogger logger) =>
        status is null || !ReferenceEquals(WorkspaceStatuses.ByName(status), WorkspaceStatuses.NotFound)
            ? Result.Succeeded()
            : Reject(workspaceName, "Status", status, logger);

    /// <summary>Validates a visibility, if one was supplied.</summary>
    /// <param name="workspaceName">The workspace being written, for the message.</param>
    /// <param name="visibility">The visibility, or null to skip.</param>
    /// <param name="logger">The logger.</param>
    [ReturnsResultCodes(20001)]
    internal static Result ValidateVisibility(string workspaceName, string? visibility, ILogger logger) =>
        visibility is null || !ReferenceEquals(WorkspaceVisibilities.ByName(visibility), WorkspaceVisibilities.NotFound)
            ? Result.Succeeded()
            : Reject(workspaceName, "Visibility", visibility, logger);

    /// <summary>Validates a join policy, if one was supplied.</summary>
    /// <param name="workspaceName">The workspace being written, for the message.</param>
    /// <param name="joinPolicy">The join policy, or null to skip.</param>
    /// <param name="logger">The logger.</param>
    [ReturnsResultCodes(20001)]
    internal static Result ValidateJoinPolicy(string workspaceName, string? joinPolicy, ILogger logger) =>
        joinPolicy is null || !ReferenceEquals(WorkspaceJoinPolicies.ByName(joinPolicy), WorkspaceJoinPolicies.NotFound)
            ? Result.Succeeded()
            : Reject(workspaceName, "JoinPolicy", joinPolicy, logger);

    /// <summary>
    /// Validates the role an AutoApprove workspace grants, against the join policy it would be stored with.
    /// </summary>
    /// <remarks>
    /// Required when the policy auto-approves and refused otherwise, so the stored value always means
    /// what the policy does with it (FDW-1070). A role that manages members (Owner, Steward) is never
    /// handed to whoever asks: that would let anyone who can find the workspace decide who else is in it.
    /// </remarks>
    /// <param name="workspace">The workspace being written, with the roles it will have.</param>
    /// <param name="joinPolicy">The join policy the workspace will have.</param>
    /// <param name="autoApproveRole">The role it will grant on auto-approval, or null.</param>
    /// <param name="logger">The logger.</param>
    [ReturnsResultCodes(20010)]
    internal static Result ValidateAutoApproveRole(IWorkspaceImplementationConfiguration workspace, string joinPolicy, string? autoApproveRole, ILogger logger)
    {
        if (!WorkspaceJoinPolicies.ByName(joinPolicy).AutoApproves)
        {
            return autoApproveRole is null
                ? Result.Succeeded()
                : RejectAutoApproveRole(workspace.Name, autoApproveRole, $"applies only to an AutoApprove join policy, not '{joinPolicy}'", logger);
        }

        if (string.IsNullOrWhiteSpace(autoApproveRole))
            return RejectAutoApproveRole(workspace.Name, string.Empty, "is required when the join policy is AutoApprove", logger);

        var role = WorkspaceRoles.ByName(workspace, autoApproveRole);
        if (!WorkspaceRoles.IsKnown(role))
            return RejectAutoApproveRole(workspace.Name, autoApproveRole, "is not a role of the workspace", logger);

        return role.MayManageMembers
            ? RejectAutoApproveRole(workspace.Name, autoApproveRole, "manages members, and is never granted to whoever asks", logger)
            : Result.Succeeded();
    }

    [ReturnsResultCodes(20010)]
    private static Result RejectAutoApproveRole(string workspaceName, string value, string reason, ILogger logger) =>
        Failure.From(WorkspacesResultCodes.ByName("WorkspaceAutoApproveRoleInvalid"), logger, ResultDetails.Create("name", workspaceName, "value", value, "reason", reason));

    [ReturnsResultCodes(20001)]
    private static Result Reject(string workspaceName, string field, string value, ILogger logger) =>
        Failure.From(WorkspacesResultCodes.ByName("WorkspaceLifecycleValueInvalid"), logger, ResultDetails.Create("name", workspaceName, "field", field, "value", value));
}
