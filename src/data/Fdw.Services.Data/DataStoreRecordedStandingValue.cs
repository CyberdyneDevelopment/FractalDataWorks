using System;
using System.Text.Json;
using Fdw.Services.Workspaces;

namespace Fdw.Services.Data;

/// <summary>The record of standing given in a workspace that owns paths or containers (FDW-8121): which workspace, to whom, and which role.</summary>
/// <param name="WorkspaceId">The workspace's durable Id.</param>
/// <param name="Workspace">The workspace's name.</param>
/// <param name="OrganizationId">The organization the workspace belongs to.</param>
/// <param name="SubjectType">Whether a user or a role was given it; null when whoever asks to join will be.</param>
/// <param name="SubjectId">Which one; null when whoever asks to join will be.</param>
/// <param name="Role">The member role given.</param>
internal sealed record DataStoreRecordedStandingValue(
    Guid WorkspaceId,
    string Workspace,
    Guid OrganizationId,
    string? SubjectType,
    Guid? SubjectId,
    string Role)
{
    /// <summary>The value for a grant in a workspace.</summary>
    /// <param name="workspace">The workspace.</param>
    /// <param name="grant">What is given, and to whom.</param>
    /// <returns>The value as the text the record keeps.</returns>
    internal static string Of(IWorkspaceImplementationConfiguration workspace, WorkspaceStandingGrant grant) =>
        JsonSerializer.Serialize(new DataStoreRecordedStandingValue(
            workspace.Id, workspace.Name, workspace.OrganizationId, grant.SubjectType, grant.SubjectId, grant.Role));
}
