using System;
using System.Collections.Generic;
using System.Linq;
using Fdw.Services.Workspaces.Abstractions;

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
    /// <returns>The list shape.</returns>
    internal static WorkspaceSummaryResponse ToSummary(IWorkspaceImplementationConfiguration config, WorkspaceOwnership ownership) => new()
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
        HoldsDevelopmentWork = config.HoldsDevelopmentWork,
        AcceptsPromotions = config.AcceptsPromotions,
        Status = config.Status,
        Visibility = config.Visibility,
        JoinPolicy = config.JoinPolicy,
        AutoApproveRole = config.AutoApproveRole,
        OwnerUserId = config.OwnerUserId,
        CreatedAt = config.CreateDate,
        ItemTypes = ItemTypes(config),
    };

    /// <summary>Projects a configuration onto its detail shape, children included.</summary>
    /// <param name="config">The workspace configuration.</param>
    /// <param name="ownership">The tenant that owns it and the organization that names it as its default.</param>
    /// <param name="access">What the caller may do with it and its items: an item of a type they are not shown is left out.</param>
    /// <returns>The detail shape.</returns>
    internal static WorkspaceDetailResponse ToDetail(IWorkspaceImplementationConfiguration config, WorkspaceOwnership ownership, WorkspaceItemAccess access) => new()
    {
        Id = config.Id,
        TenantId = ownership.TenantId,
        DefaultForOrganization = Organization(ownership),
        Name = config.Name,
        DisplayName = config.DisplayName,
        Description = config.Description,
        ClassificationId = config.ClassificationId,
        Purpose = config.Purpose,
        HoldsDevelopmentWork = config.HoldsDevelopmentWork,
        AcceptsPromotions = config.AcceptsPromotions,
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
        Resources = config.Resources.Where(r => access.On(r.ResourceType).MayView).Select(r => new WorkspaceResourceDto
        {
            Id = r.Id,
            ResourceType = r.ResourceType,
            ResourceId = r.ResourceId,
            Relationship = r.Relationship,
        }).ToList(),
        Relationships = config.Relationships.Where(_ => access.On(MapKinds.DataSet).MayView).Select(r => new WorkspaceRelationshipDto
        {
            Id = r.Id,
            LeftDataSetId = r.LeftDataSetId,
            LeftFieldId = r.LeftFieldId,
            RightDataSetId = r.RightDataSetId,
            RightFieldId = r.RightFieldId,
            Cardinality = r.Cardinality,
        }).ToList(),
        ItemTypes = ItemTypes(config),
        Roles = Roles(config),
        ItemRights = [.. ItemTypes(config).Select(name => ToRight(name, access.On(name)))],
        MayChangeWorkspace = access.MayChangeWorkspace,
        MayManageMembers = access.MayManageMembers,
        MayManageRoles = access.MayManageRoles,
    };

    /// <summary>The roles of a workspace, those every workspace has first.</summary>
    /// <param name="config">The workspace configuration.</param>
    /// <returns>The roles.</returns>
    internal static IList<WorkspaceRoleDto> Roles(IWorkspaceImplementationConfiguration config)
        => [.. WorkspaceRoles.Names(config).Select(name => ToRole(config, WorkspaceRoles.ByName(config, name)))];

    /// <summary>Projects one role of a workspace.</summary>
    /// <param name="config">The workspace configuration.</param>
    /// <param name="role">The role.</param>
    /// <returns>The role, with the rights its rows state; none for a role that holds every right.</returns>
    internal static WorkspaceRoleDto ToRole(IWorkspaceImplementationConfiguration config, IWorkspaceRole role) => new()
    {
        Name = role.Name,
        Rank = role.Rank,
        MayChangeWorkspace = role.MayChangeWorkspace,
        MayManageMembers = role.MayManageMembers,
        HoldsEveryRight = role.HoldsEveryRight,
        Rights = [.. WorkspaceRoles.RightsOf(config, role.Name).Select(right => ToRight(right.ItemType, new WorkspaceItemRights(right.MayView, right.MayRead, right.MayAdd, right.MayManage)))],
    };

    // The names of the item types a workspace holds, in name order.
    private static IList<string> ItemTypes(IWorkspaceImplementationConfiguration config)
        => [.. config.ItemTypes.Where(held => held.IsCurrent && !held.IsDeleted).Select(held => held.Name).OrderBy(name => name, StringComparer.Ordinal)];

    private static WorkspaceRoleRightDto ToRight(string itemType, WorkspaceItemRights rights) => new()
    {
        ItemType = itemType,
        MayView = rights.MayView,
        MayRead = rights.MayRead,
        MayAdd = rights.MayAdd,
        MayManage = rights.MayManage,
    };
}
