using System.Linq;
using Fdw.Results;
using Fdw.Services.Workspaces.Abstractions;
using Microsoft.Extensions.Logging;

namespace Fdw.Services.Workspaces.Endpoints;

/// <summary>
/// Projects workspace configurations onto their wire shapes.
/// </summary>
/// <remarks>
/// One place, because five endpoints return the same two shapes and a per-endpoint projection is
/// how two of them quietly start disagreeing about what a workspace looks like.
/// </remarks>
internal static class WorkspaceResponseMapper
{
    // None is a real answer here: no organization names this workspace as its default.
    private static WorkspaceOrganizationReference? Organization(WorkspaceOwnership ownership)
        => ownership.DefaultFor is { } organization
            ? new WorkspaceOrganizationReference { Id = organization.Id, Name = organization.Name }
            : null;

    /// <summary>Projects a configuration onto its list shape.</summary>
    /// <param name="config">The workspace configuration.</param>
    /// <param name="ownership">The tenant that owns it and the organization that names it as its default.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The list shape, or <c>WorkspaceImplementationUnregistered</c> when the row names no registered workspace type (FDW-9443).</returns>
    internal static IGenericResult<WorkspaceSummaryResponse> ToSummary(IWorkspaceImplementationConfiguration config, WorkspaceOwnership ownership, ILogger logger)
    {
        var type = WorkspaceTypeReader.Read(config, logger);
        return type.IsFailure
            ? type.ToNewResult<WorkspaceSummaryResponse>()
            : GenericResult<WorkspaceSummaryResponse>.Success(Summary(config, ownership, type.Value!));
    }

    /// <summary>Projects a configuration onto its detail shape, children included.</summary>
    /// <param name="config">The workspace configuration.</param>
    /// <param name="ownership">The tenant that owns it and the organization that names it as its default.</param>
    /// <param name="logger">The logger.</param>
    /// <returns>The detail shape, or <c>WorkspaceImplementationUnregistered</c> when the row names no registered workspace type (FDW-9443).</returns>
    internal static IGenericResult<WorkspaceDetailResponse> ToDetail(IWorkspaceImplementationConfiguration config, WorkspaceOwnership ownership, ILogger logger)
    {
        var type = WorkspaceTypeReader.Read(config, logger);
        return type.IsFailure
            ? type.ToNewResult<WorkspaceDetailResponse>()
            : GenericResult<WorkspaceDetailResponse>.Success(Detail(config, ownership, type.Value!));
    }

    private static WorkspaceSummaryResponse Summary(IWorkspaceImplementationConfiguration config, WorkspaceOwnership ownership, IWorkspaceType type) => new()
    {
        Id = config.Id,
        TenantId = ownership.TenantId,
        DefaultForOrganization = Organization(ownership),
        OrganizationId = config.OrganizationId,
        Name = config.Name,
        DisplayName = config.DisplayName,
        Description = config.Description,
        ClassificationId = config.ClassificationId,
        Purpose = config.Purpose,
        Implementation = type.Name,
        Status = config.Status,
        Visibility = config.Visibility,
        JoinPolicy = config.JoinPolicy,
        AutoApproveRole = config.AutoApproveRole,
        OwnerUserId = config.OwnerUserId,
        CreatedAt = config.CreateDate,
    };
    private static WorkspaceDetailResponse Detail(IWorkspaceImplementationConfiguration config, WorkspaceOwnership ownership, IWorkspaceType type) => new()
    {
        Id = config.Id,
        TenantId = ownership.TenantId,
        DefaultForOrganization = Organization(ownership),
        Name = config.Name,
        DisplayName = config.DisplayName,
        Description = config.Description,
        ClassificationId = config.ClassificationId,
        Purpose = config.Purpose,
        Implementation = type.Name,
        Status = config.Status,
        Visibility = config.Visibility,
        JoinPolicy = config.JoinPolicy,
        AutoApproveRole = config.AutoApproveRole,
        OwnerUserId = config.OwnerUserId,
        OrganizationId = config.OrganizationId,
        StandInSeed = config.StandInSeed,
        CreatedAt = config.CreateDate,
        ModifiedAt = config.ModifyDate,
        Members = config.Members.Select(m => new WorkspaceMemberDto
        {
            Id = m.Id,
            SubjectType = m.SubjectType,
            SubjectId = m.SubjectId,
            MemberRole = m.MemberRole,
            State = m.State,
            JoinedAt = m.JoinedAt,
        }).ToList(),
        Resources = config.Resources.Select(r => new WorkspaceResourceDto
        {
            Id = r.Id,
            ResourceType = r.ResourceType,
            ResourceId = r.ResourceId,
            Relationship = r.Relationship,
        }).ToList(),
        Relationships = config.Relationships.Select(r => new WorkspaceRelationshipDto
        {
            Id = r.Id,
            LeftDataSetId = r.LeftDataSetId,
            LeftFieldId = r.LeftFieldId,
            RightDataSetId = r.RightDataSetId,
            RightFieldId = r.RightFieldId,
            Cardinality = r.Cardinality,
        }).ToList(),
    };
}
